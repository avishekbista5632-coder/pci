using Microsoft.Extensions.Options;
using PCI.Application.DTOs.Auth;
using PCI.Application.DTOs.Projects;
using PCI.Application.Validators;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Security;

namespace PCI.UnitTests;

public class SecurityAndValidationTests
{
    [Fact]
    public void PasswordHasher_HashesAndVerifiesCorrectly()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash1 = hasher.HashPassword("NepalInfra#2026");
        var hash2 = hasher.HashPassword("NepalInfra#2026");

        Assert.NotEqual(hash1, hash2); // unique random salt per hash
        Assert.True(hasher.VerifyPassword("NepalInfra#2026", hash1));
        Assert.False(hasher.VerifyPassword("WrongPassword1", hash1));
    }

    [Fact]
    public void JwtTokenService_CreatesValidAccessAndRefreshTokens()
    {
        var svc = new JwtTokenService(Options.Create(new JwtOptions
        {
            Issuer = "pci-api",
            Audience = "pci-web",
            SecretKey = "UNIT_TEST_SECRET_KEY_AT_LEAST_32_CHARACTERS_LONG",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        }));

        var user = new User { Email = "engineer@nepalinfra.np", FullName = "Sita Sharma" };
        var (token, expires) = svc.CreateAccessToken(user);
        var (plainRefresh, hashRefresh, refreshExpires) = svc.CreateRefreshToken();

        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.True(expires > DateTimeOffset.UtcNow);
        Assert.False(string.IsNullOrWhiteSpace(plainRefresh));
        Assert.Equal(64, hashRefresh.Length);
        Assert.Equal(hashRefresh, svc.HashToken(plainRefresh));
        Assert.True(refreshExpires > DateTimeOffset.UtcNow.AddDays(6));
    }

    [Fact]
    public void ProjectValidator_RejectsCompletionBeforeStartDate()
    {
        var validator = new CreateProjectRequestValidator();
        var req = new CreateProjectRequest(
            "Mugling-Narayangadh Road Upgrade",
            "MNR-01",
            "Department of Roads",
            "Himalayan Builders Pvt. Ltd.",
            "ITECO Nepal",
            "Chitwan, Nepal",
            ProjectType.Road,
            "DOR-2082-09",
            450000000m,
            "NPR",
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 4, 1));

        var result = validator.Validate(req);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "CompletionDate");
    }

    [Fact]
    public void RegisterValidator_EnforcesPasswordStrength()
    {
        var validator = new RegisterRequestValidator();
        var weak = new RegisterRequest("a@b.com", "weak", "Test User", null, null, null);
        Assert.False(validator.Validate(weak).IsValid);

        var strong = new RegisterRequest("a@b.com", "StrongPass1", "Test User", null, null, "Org");
        Assert.True(validator.Validate(strong).IsValid);
    }
}
