using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PCI.Application.DTOs.Auth;
using PCI.Application.DTOs.Organizations;
using PCI.Application.DTOs.Projects;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;

namespace PCI.IntegrationTests;

public class PciApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestConnectionString =
        "Host=127.0.0.1;Port=55432;Database=pci_test_db;Username=pci_user;Password=change_me_dev_password";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", TestConnectionString);
        builder.UseSetting("Jwt:SecretKey", "INTEGRATION_TEST_JWT_SIGNING_KEY_32_CHARS_MINIMUM");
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
        await base.DisposeAsync();
    }
}

[CollectionDefinition("PostgresDb", DisableParallelization = true)]
public class PostgresDbCollection : ICollectionFixture<PciApiFactory> { }

[Collection("PostgresDb")]
public class Phase1AuthOrgProjectTests : IClassFixture<PciApiFactory>
{
    private readonly PciApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Phase1AuthOrgProjectTests(PciApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Register_Login_RefreshRotation_And_ReplayDetection_Works()
    {
        using var client = _factory.CreateClient();

        // Register user + initial organization
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "admin1@himalayanbuild.np",
            "SecurePass123",
            "Aarav Adhikari",
            "+977-9800000001",
            "Project Director",
            "Himalayan Build Corp"));

        Assert.Equal(HttpStatusCode.Created, regRes.StatusCode);
        var auth = await regRes.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(auth);
        Assert.Single(auth!.User.Organizations);
        Assert.Equal(OrganizationRole.OrganizationAdmin, auth.User.Organizations[0].Role);

        // Refresh rotation succeeds once
        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshTokenRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        var rotated = await refreshRes.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(rotated);
        Assert.NotEqual(auth.RefreshToken, rotated!.RefreshToken);

        // Replaying old refresh token fails and revokes token family
        var replayRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshTokenRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, replayRes.StatusCode);

        var revokedFamilyRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshTokenRequest(rotated.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, revokedFamilyRes.StatusCode);
    }

    [Fact]
    public async Task PasswordReset_Workflow_UpdatesPasswordAndRevokesSessions()
    {
        using var client = _factory.CreateClient();
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "resetuser@nepal.np",
            "InitialPass123",
            "Bikash Thapa",
            null,
            null,
            "Thapa Infra"));
        Assert.Equal(HttpStatusCode.Created, regRes.StatusCode);

        var forgotRes = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest("resetuser@nepal.np"));
        Assert.Equal(HttpStatusCode.OK, forgotRes.StatusCode);
        using var forgotJson = JsonDocument.Parse(await forgotRes.Content.ReadAsStringAsync());
        var devToken = forgotJson.RootElement.GetProperty("devResetToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(devToken));

        var resetRes = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetPasswordRequest("resetuser@nepal.np", devToken!, "UpdatedPass456"));
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);

        var oldLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("resetuser@nepal.np", "InitialPass123"));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("resetuser@nepal.np", "UpdatedPass456"));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Fact]
    public async Task OrganizationIsolation_And_ProjectAuthorization_EnforcedStrictly()
    {
        using var clientA = _factory.CreateClient();
        using var clientB = _factory.CreateClient();
        using var clientViewer = _factory.CreateClient();

        // Org A Admin
        var regA = await clientA.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "orgA@infra.np", "StrongPass123", "Org A Admin", null, null, "Org A Engineering"));
        var authA = (await regA.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        var orgAId = authA.User.Organizations[0].OrganizationId;
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authA.AccessToken);

        // Org B Admin
        var regB = await clientB.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "orgB@infra.np", "StrongPass123", "Org B Admin", null, null, "Org B Consultants"));
        var authB = (await regB.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        var orgBId = authB.User.Organizations[0].OrganizationId;
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authB.AccessToken);

        // Org A creates a Hydropower project
        var createProj = await clientA.PostAsJsonAsync($"/api/v1/orgs/{orgAId}/projects", new CreateProjectRequest(
            "Seti River Hydropower Intake",
            "SRHI-2082",
            "Nepal Electricity Authority",
            "Org A Engineering",
            "Hydro Consult Nepal",
            "Tanahun, Gandaki Province",
            ProjectType.Hydropower,
            "NEA-HYD-2082-04",
            1250000000m,
            "NPR",
            new DateOnly(2026, 1, 15),
            new DateOnly(2028, 1, 15)));
        Assert.Equal(HttpStatusCode.Created, createProj.StatusCode);
        var projA = (await createProj.Content.ReadFromJsonAsync<ProjectDto>(JsonOpts))!;

        // Cross-org isolation: Org B Admin MUST NOT read Org A or Org A's project
        var crossOrgGet = await clientB.GetAsync($"/api/v1/orgs/{orgAId}/projects");
        Assert.Equal(HttpStatusCode.Forbidden, crossOrgGet.StatusCode);

        var crossProjGet = await clientB.GetAsync($"/api/v1/orgs/{orgAId}/projects/{projA.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, crossProjGet.StatusCode);

        // Project-level authorization: Register SiteEngineer in Org A but DO NOT assign to projA yet
        var regEng = await clientViewer.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "site.eng@infra.np", "StrongPass123", "Ramesh Gurung", null, "Site Engineer", null));
        var authEng = (await regEng.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts))!;
        clientViewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authEng.AccessToken);

        var addMemberRes = await clientA.PostAsJsonAsync($"/api/v1/orgs/{orgAId}/members",
            new AddOrganizationMemberRequest("site.eng@infra.np", OrganizationRole.SiteEngineer));
        Assert.Equal(HttpStatusCode.OK, addMemberRes.StatusCode);

        // Before assignment, Site Engineer sees 0 projects and gets 403 on projA
        var engProjectsBefore = await clientViewer.GetFromJsonAsync<List<ProjectDto>>($"/api/v1/orgs/{orgAId}/projects", JsonOpts);
        Assert.Empty(engProjectsBefore!);

        var engProjForbidden = await clientViewer.GetAsync($"/api/v1/orgs/{orgAId}/projects/{projA.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, engProjForbidden.StatusCode);

        // Assign Site Engineer to projA -> now allowed to read, but still forbidden from creating projects
        var assignRes = await clientA.PostAsJsonAsync($"/api/v1/orgs/{orgAId}/projects/{projA.Id}/members",
            new AssignProjectMemberRequest(authEng.User.Id, OrganizationRole.SiteEngineer));
        Assert.Equal(HttpStatusCode.OK, assignRes.StatusCode);

        var engProjAllowed = await clientViewer.GetAsync($"/api/v1/orgs/{orgAId}/projects/{projA.Id}");
        Assert.Equal(HttpStatusCode.OK, engProjAllowed.StatusCode);

        var engCannotCreate = await clientViewer.PostAsJsonAsync($"/api/v1/orgs/{orgAId}/projects", new CreateProjectRequest(
            "Unauthorized Project", "UNAUTH-1", "Client", "Contractor", null, "Kathmandu",
            ProjectType.Road, "C-1", null, "NPR", null, null));
        Assert.Equal(HttpStatusCode.Forbidden, engCannotCreate.StatusCode);

        // Prevent cross-org user assignment
        var crossAssign = await clientA.PostAsJsonAsync($"/api/v1/orgs/{orgAId}/projects/{projA.Id}/members",
            new AssignProjectMemberRequest(authB.User.Id, OrganizationRole.Viewer));
        Assert.Equal(HttpStatusCode.BadRequest, crossAssign.StatusCode);
    }
}
