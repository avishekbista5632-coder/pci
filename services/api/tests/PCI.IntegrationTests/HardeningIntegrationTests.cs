using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PCI.Application.DTOs.Auth;
using PCI.Application.DTOs.Projects;
using PCI.Application.DTOs.Requirements;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.IntegrationTests;

public class CapturingEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue(message);
        return Task.CompletedTask;
    }
}

public class HardeningFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public CapturingEmailSender EmailSender { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", PciApiFactory.TestConnectionString);
        builder.UseSetting("Jwt:SecretKey", "INTEGRATION_TEST_JWT_SIGNING_KEY_32_CHARS_MINIMUM");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PciDbContext>();
        await db.Database.ExecuteSqlRawAsync("DROP SCHEMA IF EXISTS public CASCADE; CREATE SCHEMA public;");
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync() => await base.DisposeAsync();
}

[Collection("PostgresDb")]
public class HardeningIntegrationTests : IClassFixture<HardeningFactory>
{
    private readonly HardeningFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public HardeningIntegrationTests(HardeningFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ExtractionJobRecovery_ReEnqueuesPendingAndReconcilesStaleRunningJobs()
    {
        using var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "recovery@nepalinfra.np", "StrongPass123", "Recovery Tester", null, null, "Recovery Org"));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        var orgId = auth.User.Organizations[0].OrganizationId;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var projRes = await client.PostAsJsonAsync($"/api/v1/orgs/{orgId}/projects", new CreateProjectRequest(
            "Recovery Highway", "REC-01", "DoR", "Contractor", null, "Pokhara",
            ProjectType.Road, "DOR-REC-01", 100000m, "NPR", null, null));
        var proj = (await projRes.Content.ReadFromJsonAsync<ProjectDto>(JsonOpts))!;

        Guid queuedJobId, retryingJobId, staleRecoverableId, staleExhaustedId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PciDbContext>();
            var doc = new Document
            {
                OrganizationId = orgId,
                ProjectId = proj.Id,
                Title = "Recovery Doc",
                Category = DocumentCategory.ContractAgreement
            };
            db.Documents.Add(doc);
            var version = new DocumentVersion
            {
                OrganizationId = orgId,
                ProjectId = proj.Id,
                DocumentId = doc.Id,
                VersionNumber = 1,
                OriginalFileName = "recovery.pdf",
                MimeType = "application/pdf",
                FileType = DocumentFileType.Pdf,
                FileSizeBytes = 100,
                FileHashSha256 = "abc123",
                StorageKey = "k/recovery.pdf",
                ProcessingStatus = ProcessingStatus.Queued,
                UploadedByUserId = auth.User.Id
            };
            db.DocumentVersions.Add(version);
            doc.CurrentVersionId = version.Id;

            var jQueued = new ExtractionJob
            {
                OrganizationId = orgId, ProjectId = proj.Id, DocumentVersionId = version.Id,
                JobType = ExtractionJobType.TextAndOcrExtraction, Status = ExtractionJobStatus.Queued,
                IdempotencyKey = "k1", AttemptCount = 0, MaxAttempts = 3
            };
            var jRetrying = new ExtractionJob
            {
                OrganizationId = orgId, ProjectId = proj.Id, DocumentVersionId = version.Id,
                JobType = ExtractionJobType.TextAndOcrExtraction, Status = ExtractionJobStatus.Retrying,
                IdempotencyKey = "k2", AttemptCount = 1, MaxAttempts = 3
            };
            var jStaleRecoverable = new ExtractionJob
            {
                OrganizationId = orgId, ProjectId = proj.Id, DocumentVersionId = version.Id,
                JobType = ExtractionJobType.TextAndOcrExtraction, Status = ExtractionJobStatus.Running,
                IdempotencyKey = "k3", AttemptCount = 1, MaxAttempts = 3,
                StartedAt = DateTimeOffset.UtcNow.AddMinutes(-30)
            };
            var jStaleExhausted = new ExtractionJob
            {
                OrganizationId = orgId, ProjectId = proj.Id, DocumentVersionId = version.Id,
                JobType = ExtractionJobType.TextAndOcrExtraction, Status = ExtractionJobStatus.Running,
                IdempotencyKey = "k4", AttemptCount = 3, MaxAttempts = 3,
                StartedAt = DateTimeOffset.UtcNow.AddMinutes(-30)
            };

            db.ExtractionJobs.AddRange(jQueued, jRetrying, jStaleRecoverable, jStaleExhausted);
            await db.SaveChangesAsync();

            queuedJobId = jQueued.Id;
            retryingJobId = jRetrying.Id;
            staleRecoverableId = jStaleRecoverable.Id;
            staleExhaustedId = jStaleExhausted.Id;

            var recovery = scope.ServiceProvider.GetRequiredService<IExtractionJobRecoveryService>();
            var enqueuedFirst = await recovery.RecoverPendingJobsAsync(TimeSpan.FromMinutes(15));
            Assert.Equal(3, enqueuedFirst);

            // Second sweep must deduplicate already queued job IDs
            var enqueuedSecond = await recovery.RecoverPendingJobsAsync(TimeSpan.FromMinutes(15));
            Assert.Equal(0, enqueuedSecond);

            var updatedRecoverable = await db.ExtractionJobs.IgnoreQueryFilters().FirstAsync(j => j.Id == staleRecoverableId);
            var updatedExhausted = await db.ExtractionJobs.IgnoreQueryFilters().FirstAsync(j => j.Id == staleExhaustedId);
            Assert.Equal(ExtractionJobStatus.Retrying, updatedRecoverable.Status);
            Assert.Equal(ExtractionJobStatus.Failed, updatedExhausted.Status);

            var failNotif = await db.Notifications.IgnoreQueryFilters()
                .FirstOrDefaultAsync(n => n.UserId == auth.User.Id && n.Type == NotificationType.ExtractionFailed);
            Assert.NotNull(failNotif);
        }

        // Release queued items cleanly so test worker queue stays clean
        using var relScope = _factory.Services.CreateScope();
        var queue = relScope.ServiceProvider.GetRequiredService<IExtractionJobQueue>();
        queue.MarkReleased(queuedJobId);
        queue.MarkReleased(retryingJobId);
        queue.MarkReleased(staleRecoverableId);
    }

    [Fact]
    public async Task EmailSender_DispatchesPasswordReset_And_OverdueDeadlineEmails()
    {
        using var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "alerts@nepalinfra.np", "StrongPass123", "Alert Engineer", null, "QA Engineer", "Alert Org"));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        var orgId = auth.User.Organizations[0].OrganizationId;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // 1. Password reset email
        var forgotRes = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest("alerts@nepalinfra.np"));
        Assert.Equal(HttpStatusCode.OK, forgotRes.StatusCode);
        Assert.Contains(_factory.EmailSender.Sent, m =>
            m.ToEmail == "alerts@nepalinfra.np" && m.Subject.Contains("Password Reset", StringComparison.OrdinalIgnoreCase));

        // 2. Overdue requirement email
        var projRes = await client.PostAsJsonAsync($"/api/v1/orgs/{orgId}/projects", new CreateProjectRequest(
            "Alert Bridge", "ALT-01", "DoR", "Contractor", null, "Chitwan",
            ProjectType.Bridge, "DOR-ALT-01", 500000m, "NPR", null, null));
        var proj = (await projRes.Content.ReadFromJsonAsync<ProjectDto>(JsonOpts))!;

        var reqRes = await client.PostAsJsonAsync($"/api/v1/orgs/{orgId}/projects/{proj.Id}/requirements",
            new CreateRequirementRequest(
                "Submit Soil Test",
                "Submit geotechnical borehole log",
                RequirementCategory.MaterialTesting,
                "Quality Engineer",
                null,
                new List<string> { "Borehole Report" },
                null, null, null, null, null,
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)),
                7,
                false));
        Assert.Equal(HttpStatusCode.Created, reqRes.StatusCode);
        var createdReq = (await reqRes.Content.ReadFromJsonAsync<RequirementDetailDto>(JsonOpts))!;

        await client.PostAsJsonAsync($"/api/v1/orgs/{orgId}/projects/{proj.Id}/requirements/{createdReq.Id}/assign",
            new AssignRequirementRequest(auth.User.Id, true));

        var remRes = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{proj.Id}/deadlines/check-reminders", null);
        Assert.Equal(HttpStatusCode.OK, remRes.StatusCode);

        Assert.Contains(_factory.EmailSender.Sent, m =>
            m.ToEmail == "alerts@nepalinfra.np" && m.Subject.Contains("Overdue requirement", StringComparison.OrdinalIgnoreCase));
    }
}
