using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PCI.Application.DTOs.Analytics;
using PCI.Application.DTOs.Auth;
using PCI.Application.DTOs.Documents;
using PCI.Application.DTOs.Evidence;
using PCI.Application.DTOs.Projects;
using PCI.Application.DTOs.Requirements;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.IntegrationTests;

public class StubDocumentIntelligenceClient : IDocumentIntelligenceClient
{
    public Task<PyTextExtractResponse> ExtractTextAsync(PyTextExtractRequest request, CancellationToken ct = default)
    {
        var resp = new PyTextExtractResponse(
            request.DocumentVersionId,
            "Pdf",
            2,
            0,
            new List<PyExtractedPage>
            {
                new(1, "NativePdf", null, "Clause 4.2 Quality Assurance Plan must be submitted within 28 days.", null, new()),
                new(2, "NativePdf", null, "Clause 7.1 Concrete cube compressive strength lab reports required before pouring.", null, new())
            },
            new());
        return Task.FromResult(resp);
    }

    public Task<PyAiExtractResponse> ExtractRequirementsAsync(PyAiExtractRequest request, CancellationToken ct = default)
    {
        var resp = new PyAiExtractResponse(
            request.DocumentId,
            request.DocumentVersionId,
            "Contract Agreement",
            "gpt-4o-mini",
            request.PromptVersion,
            320,
            140,
            new List<PyRequirementCandidate>
            {
                new(
                    "Submit Quality Assurance Plan",
                    "Contractor must submit QAP within 28 days.",
                    "Quality Assurance",
                    "Contractor",
                    null,
                    "Once",
                    new List<string> { "Approved Quality Assurance Plan" },
                    request.DocumentId,
                    1,
                    "4.2",
                    "Clause 4.2 Quality Assurance Plan must be submitted within 28 days.",
                    true,
                    false,
                    null,
                    0.95),
                new(
                    "Concrete Cube Strength Lab Report",
                    "Submit 28-day concrete cube compressive strength test report.",
                    "Material Testing",
                    "Quality Engineer",
                    DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)).ToString("yyyy-MM-dd"),
                    "Per-Lot",
                    new List<string> { "Lab Test Certificate" },
                    request.DocumentId,
                    2,
                    "7.1",
                    "Clause 7.1 Concrete cube compressive strength lab reports required before pouring.",
                    true,
                    false,
                    null,
                    0.92)
            },
            0,
            new());
        return Task.FromResult(resp);
    }
}

public class PciFullWorkflowFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _storageDir = Path.Combine(Path.GetTempPath(), "pci-test-storage-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", PciApiFactory.TestConnectionString);
        builder.UseSetting("Jwt:SecretKey", "INTEGRATION_TEST_JWT_SIGNING_KEY_32_CHARS_MINIMUM");
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:LocalRootPath", _storageDir);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDocumentIntelligenceClient>();
            services.AddSingleton<IDocumentIntelligenceClient, StubDocumentIntelligenceClient>();
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PciDbContext>();
        await db.Database.ExecuteSqlRawAsync("DROP SCHEMA IF EXISTS public CASCADE; CREATE SCHEMA public;");
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        if (Directory.Exists(_storageDir))
            Directory.Delete(_storageDir, recursive: true);
        await base.DisposeAsync();
    }
}

[Collection("PostgresDb")]
public class Phase2To5EndToEndTests : IClassFixture<PciFullWorkflowFactory>
{
    private readonly PciFullWorkflowFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Phase2To5EndToEndTests(PciFullWorkflowFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task UploadSecurity_RejectsFakePdf_And_EicarMalware()
    {
        using var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "sec@infra.np", "StrongPass123", "Security Tester", null, null, "Sec Org"));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        var orgId = auth.User.Organizations[0].OrganizationId;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var projRes = await client.PostAsJsonAsync($"/api/v1/orgs/{orgId}/projects", new CreateProjectRequest(
            "Kathmandu Ring Road", "KRR-01", "DoR", "Contractor", null, "Kathmandu",
            ProjectType.Road, "DOR-01", 1000000m, "NPR", null, null));
        var proj = (await projRes.Content.ReadFromJsonAsync<ProjectDto>(JsonOpts))!;

        // 1. Spoofed PDF (EXE/text bytes with .pdf extension)
        using var spoofForm = new MultipartFormDataContent();
        spoofForm.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("MZ_NOT_A_PDF")), "file", "evil.pdf");
        var spoofResp = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{proj.Id}/documents", spoofForm);
        Assert.Equal(HttpStatusCode.BadRequest, spoofResp.StatusCode);

        // 2. EICAR test signature inside PDF wrapper
        using var eicarForm = new MultipartFormDataContent();
        var eicarBytes = Encoding.ASCII.GetBytes("%PDF-1.4\nX5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*\n");
        eicarForm.Add(new ByteArrayContent(eicarBytes), "file", "eicar.pdf");
        var eicarResp = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{proj.Id}/documents", eicarForm);
        Assert.Equal(HttpStatusCode.BadRequest, eicarResp.StatusCode);
    }

    [Fact]
    public async Task EndToEnd_ContractUpload_AiExtraction_HumanReview_Evidence_Analytics_And_Reports()
    {
        using var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "pm@nepalbridge.np", "StrongPass123", "Prakash Rai", null, "Project Manager", "Nepal Bridge Builders"));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        var orgId = auth.User.Organizations[0].OrganizationId;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // 1. Create Project
        var projRes = await client.PostAsJsonAsync($"/api/v1/orgs/{orgId}/projects", new CreateProjectRequest(
            "Narayani Cable-Stayed Bridge", "NCB-2082", "Department of Roads", "Nepal Bridge Builders",
            "GeoConsult Nepal", "Bharatpur, Chitwan", ProjectType.Bridge, "DOR-BRG-2082-11",
            980000000m, "NPR", new DateOnly(2026, 1, 1), new DateOnly(2028, 6, 30)));
        Assert.Equal(HttpStatusCode.Created, projRes.StatusCode);
        var project = (await projRes.Content.ReadFromJsonAsync<ProjectDto>(JsonOpts))!;

        // 2. Upload Contract PDF + Duplicate detection check
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF");
        using var uploadForm = new MultipartFormDataContent();
        uploadForm.Add(new ByteArrayContent(pdfBytes), "file", "contract-agreement.pdf");
        uploadForm.Add(new StringContent("Contract Agreement Vol 1"), "title");
        uploadForm.Add(new StringContent("ContractAgreement"), "category");

        var upRes = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{project.Id}/documents", uploadForm);
        Assert.Equal(HttpStatusCode.Created, upRes.StatusCode);
        var uploaded = (await upRes.Content.ReadFromJsonAsync<DocumentUploadResponse>(JsonOpts))!;
        Assert.False(uploaded.IsDuplicateHashInProject);

        // Duplicate hash detected on re-upload
        using var dupForm = new MultipartFormDataContent();
        dupForm.Add(new ByteArrayContent(pdfBytes), "file", "contract-copy.pdf");
        var dupRes = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{project.Id}/documents", dupForm);
        var dupUploaded = (await dupRes.Content.ReadFromJsonAsync<DocumentUploadResponse>(JsonOpts))!;
        Assert.True(dupUploaded.IsDuplicateHashInProject);
        Assert.Equal(uploaded.Document.Id, dupUploaded.DuplicateOfDocumentId);

        // 3. Process Text Extraction job deterministically
        using (var scope = _factory.Services.CreateScope())
        {
            var proc = scope.ServiceProvider.GetRequiredService<IExtractionProcessor>();
            await proc.ProcessJobAsync(uploaded.ExtractionJobId);
        }

        var pages = await client.GetFromJsonAsync<List<DocumentExtractionPageDto>>(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/documents/{uploaded.Document.Id}/versions/{uploaded.Version.Id}/extractions",
            JsonOpts);
        Assert.Equal(2, pages!.Count);

        // 4. Trigger & process AI Requirement Extraction job
        var aiTrigger = await client.PostAsync(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/documents/{uploaded.Document.Id}/versions/{uploaded.Version.Id}/extract-requirements",
            null);
        Assert.Equal(HttpStatusCode.Accepted, aiTrigger.StatusCode);
        using var aiJson = JsonDocument.Parse(await aiTrigger.Content.ReadAsStringAsync());
        var aiJobId = aiJson.RootElement.GetProperty("jobId").GetGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var proc = scope.ServiceProvider.GetRequiredService<IExtractionProcessor>();
            await proc.ProcessJobAsync(aiJobId);
        }

        // Verify extracted requirements exist in PendingHumanReview and retain source page + clause
        var reqs = await client.GetFromJsonAsync<List<RequirementListItemDto>>(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/requirements", JsonOpts);
        Assert.Equal(2, reqs!.Count);
        Assert.All(reqs, r => Assert.Equal(RequirementVerificationStatus.PendingHumanReview, r.VerificationStatus));
        Assert.Equal(1, reqs[0].SourcePageNumber);
        Assert.Equal("4.2", reqs[0].ClauseReference);

        // 5. Human Review & Approve both requirements (plus Assign for deadline reminder test)
        foreach (var r in reqs)
        {
            var revRes = await client.PostAsJsonAsync(
                $"/api/v1/orgs/{orgId}/projects/{project.Id}/requirements/{r.Id}/review",
                new ReviewExtractedRequirementRequest(RequirementVerificationStatus.HumanApproved, "Verified against contract PDF", null));
            Assert.Equal(HttpStatusCode.OK, revRes.StatusCode);

            await client.PostAsJsonAsync(
                $"/api/v1/orgs/{orgId}/projects/{project.Id}/requirements/{r.Id}/assign",
                new AssignRequirementRequest(auth.User.Id, true));
        }

        // 6. Upload Evidence document & submit against REQ-0001
        using var evDocForm = new MultipartFormDataContent();
        evDocForm.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4\n%Approved QAP\n%%EOF")), "file", "qap-signed.pdf");
        evDocForm.Add(new StringContent("Signed Project QAP"), "title");
        evDocForm.Add(new StringContent("QualityAssurancePlan"), "category");
        var evDocRes = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{project.Id}/documents", evDocForm);
        var evDoc = (await evDocRes.Content.ReadFromJsonAsync<DocumentUploadResponse>(JsonOpts))!;

        var submitEvRes = await client.PostAsJsonAsync(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/evidence",
            new SubmitEvidenceRequest(reqs[0].Id, evDoc.Document.Id, evDoc.Version.Id, EvidenceType.ApprovedPlan, "Signed QAP v1", "Submitted for review", null));
        Assert.Equal(HttpStatusCode.Created, submitEvRes.StatusCode);
        var submittedEv = (await submitEvRes.Content.ReadFromJsonAsync<EvidenceDto>(JsonOpts))!;
        Assert.Equal(EvidenceReviewStatus.PendingReview, submittedEv.ReviewStatus);

        // Before human evidence approval, analytics must show 0% completion (1 pending, 1 overdue!)
        var preAnalytics = await client.GetFromJsonAsync<ProjectAnalyticsDto>(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/analytics", JsonOpts);
        Assert.Equal(0.0, preAnalytics!.ComplianceCompletionPercentage);
        Assert.Equal(1, preAnalytics.PendingEvidenceCount);
        Assert.Equal(1, preAnalytics.OverdueRequirements);

        // Approve evidence for REQ-0001 -> completion becomes 50% (1/2)
        var reviewEvRes = await client.PostAsJsonAsync(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/evidence/{submittedEv.Id}/review",
            new ReviewEvidenceRequest(EvidenceReviewStatus.Approved, "Approved by PM"));
        Assert.Equal(HttpStatusCode.OK, reviewEvRes.StatusCode);

        var postAnalytics = await client.GetFromJsonAsync<ProjectAnalyticsDto>(
            $"/api/v1/orgs/{orgId}/projects/{project.Id}/analytics", JsonOpts);
        Assert.Equal(50.0, postAnalytics!.ComplianceCompletionPercentage);
        Assert.Equal(1, postAnalytics.ApprovedRequirements);

        // 7. Deadline reminders check creates overdue notification for REQ-0002
        var remRes = await client.PostAsync($"/api/v1/orgs/{orgId}/projects/{project.Id}/deadlines/check-reminders", null);
        Assert.Equal(HttpStatusCode.OK, remRes.StatusCode);
        var notifs = await client.GetFromJsonAsync<List<NotificationDto>>($"/api/v1/orgs/{orgId}/notifications", JsonOpts);
        Assert.Contains(notifs!, n => n.Type == NotificationType.RequirementOverdue);

        // 8. Download PDF & Excel Compliance Reports
        var pdfReport = await client.GetAsync($"/api/v1/orgs/{orgId}/projects/{project.Id}/reports/download?reportType=ProjectComplianceSummary&format=Pdf");
        Assert.Equal(HttpStatusCode.OK, pdfReport.StatusCode);
        var pdfReportBytes = await pdfReport.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfReportBytes, 0, 5));

        var xlsxReport = await client.GetAsync($"/api/v1/orgs/{orgId}/projects/{project.Id}/reports/download?reportType=RequirementSourceTraceability&format=Excel");
        Assert.Equal(HttpStatusCode.OK, xlsxReport.StatusCode);
        var xlsxReportBytes = await xlsxReport.Content.ReadAsByteArrayAsync();
        Assert.Equal(0x50, xlsxReportBytes[0]); // PK
        Assert.Equal(0x4B, xlsxReportBytes[1]);
    }
}
