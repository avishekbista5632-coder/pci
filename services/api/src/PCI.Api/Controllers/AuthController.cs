using System.Security.Claims;
using System.Security.Cryptography;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Auth;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Security;

namespace PCI.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IAuditService _audit;
    private readonly IEmailSender _emailSender;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        PciDbContext db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IAuditService audit,
        IEmailSender emailSender,
        IWebHostEnvironment env,
        ILogger<AuthController> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _audit = audit;
        _emailSender = emailSender;
        _env = env;
        _logger = logger;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Register(
        [FromBody] RegisterRequest request,
        [FromServices] IValidator<RegisterRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        if (await _db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, ct))
            return Conflict(new { title = "Conflict", detail = "An account with this email already exists." });

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var user = new User
        {
            Email = request.Email.Trim(),
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            FullName = request.FullName.Trim(),
            PhoneNumber = request.PhoneNumber?.Trim(),
            JobTitle = request.JobTitle?.Trim()
        };
        _db.Users.Add(user);

        if (!string.IsNullOrWhiteSpace(request.OrganizationName))
        {
            var orgName = request.OrganizationName.Trim();
            var slug = await GenerateUniqueSlugAsync(orgName, ct);
            var org = new Organization
            {
                Name = orgName,
                Slug = slug,
                Country = "Nepal",
                PreferredLocale = "en-NP"
            };
            _db.Organizations.Add(org);

            _db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = org.Id,
                UserId = user.Id,
                Role = OrganizationRole.OrganizationAdmin
            });
        }

        var (plainRefresh, refreshHash, refreshExpires) = _tokenService.CreateRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            TokenFamilyId = Guid.NewGuid(),
            ExpiresAt = refreshExpires,
            CreatedByIp = HttpContext.Connection.RemoteIpAddress?.ToString()
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var (accessToken, accessExpires) = _tokenService.CreateAccessToken(user);
        var profile = await BuildUserProfileAsync(user.Id, ct);
        return CreatedAtAction(nameof(Me), new AuthResponse(accessToken, accessExpires, plainRefresh, refreshExpires, profile));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        [FromServices] IValidator<LoginRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);
        if (user == null || !user.IsActive)
            return Unauthorized(new { title = "Unauthorized", detail = "Invalid credentials." });

        if (user.LockoutEndAt.HasValue && user.LockoutEndAt.Value > DateTimeOffset.UtcNow)
            return StatusCode(StatusCodes.Status423Locked, new { title = "Account Locked", detail = "Too many failed login attempts. Try again later." });

        if (!_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= 5)
                user.LockoutEndAt = DateTimeOffset.UtcNow.AddMinutes(15);
            await _db.SaveChangesAsync(ct);
            return Unauthorized(new { title = "Unauthorized", detail = "Invalid credentials." });
        }

        user.FailedLoginAttempts = 0;
        user.LockoutEndAt = null;

        var (plainRefresh, refreshHash, refreshExpires) = _tokenService.CreateRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            TokenFamilyId = Guid.NewGuid(),
            ExpiresAt = refreshExpires,
            CreatedByIp = HttpContext.Connection.RemoteIpAddress?.ToString()
        });
        await _db.SaveChangesAsync(ct);

        var (accessToken, accessExpires) = _tokenService.CreateAccessToken(user);
        var profile = await BuildUserProfileAsync(user.Id, ct);
        return Ok(new AuthResponse(accessToken, accessExpires, plainRefresh, refreshExpires, profile));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return BadRequest(new { title = "Bad Request", detail = "Refresh token is required." });

        var hash = _tokenService.HashToken(request.RefreshToken);
        var existing = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);

        if (existing == null)
            return Unauthorized(new { title = "Unauthorized", detail = "Invalid refresh token." });

        // Refresh token replay detection: revoke entire token family
        if (existing.RevokedAt != null)
        {
            var familyTokens = await _db.RefreshTokens
                .Where(rt => rt.TokenFamilyId == existing.TokenFamilyId && rt.RevokedAt == null)
                .ToListAsync(ct);
            foreach (var t in familyTokens)
                t.RevokedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);
            return Unauthorized(new { title = "Unauthorized", detail = "Refresh token reuse detected. Session revoked." });
        }

        if (existing.IsExpired || !existing.User.IsActive)
            return Unauthorized(new { title = "Unauthorized", detail = "Refresh token expired." });

        var (newPlain, newHash, newExpires) = _tokenService.CreateRefreshToken();
        existing.RevokedAt = DateTimeOffset.UtcNow;
        existing.ReplacedByTokenHash = newHash;

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = existing.UserId,
            TokenHash = newHash,
            TokenFamilyId = existing.TokenFamilyId,
            ExpiresAt = newExpires,
            CreatedByIp = HttpContext.Connection.RemoteIpAddress?.ToString()
        });
        await _db.SaveChangesAsync(ct);

        var (accessToken, accessExpires) = _tokenService.CreateAccessToken(existing.User);
        var profile = await BuildUserProfileAsync(existing.UserId, ct);
        return Ok(new AuthResponse(accessToken, accessExpires, newPlain, newExpires, profile));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var hash = _tokenService.HashToken(request.RefreshToken);
            var existing = await _db.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);
            if (existing != null && existing.RevokedAt == null)
            {
                existing.RevokedAt = DateTimeOffset.UtcNow;
                await _db.SaveChangesAsync(ct);
            }
        }
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken ct)
    {
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);
        string? devResetToken = null;

        if (user != null && user.IsActive)
        {
            var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            _db.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = _tokenService.HashToken(rawToken),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
            });
            await _db.SaveChangesAsync(ct);

            if (_env.IsDevelopment())
                devResetToken = rawToken;

            try
            {
                await _emailSender.SendAsync(new EmailMessage(
                    user.Email,
                    user.FullName,
                    "PCI Password Reset Request",
                    $"Hello {user.FullName},\n\nUse the following password reset token within 30 minutes to reset your Project Compliance Intelligence password:\n\n{rawToken}\n\nIf you did not request this, you can safely ignore this email."),
                    ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send password reset email to {Email}.", user.Email);
            }
        }

        // Never leak whether email exists in production; return generic acknowledgement.
        return Ok(new
        {
            message = "If an account with that email exists, password reset instructions have been issued.",
            devResetToken
        });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        [FromServices] IValidator<ResetPasswordRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var tokenHash = _tokenService.HashToken(request.Token.Trim());

        var resetToken = await _db.PasswordResetTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t =>
                t.TokenHash == tokenHash &&
                t.User.NormalizedEmail == normalizedEmail &&
                t.UsedAt == null &&
                t.ExpiresAt > DateTimeOffset.UtcNow, ct);

        if (resetToken == null)
            return BadRequest(new { title = "Invalid Token", detail = "Password reset token is invalid or expired." });

        resetToken.UsedAt = DateTimeOffset.UtcNow;
        resetToken.User.PasswordHash = _passwordHasher.HashPassword(request.NewPassword);
        resetToken.User.FailedLoginAttempts = 0;
        resetToken.User.LockoutEndAt = null;

        // Revoke all active refresh tokens for security.
        var activeTokens = await _db.RefreshTokens
            .Where(rt => rt.UserId == resetToken.UserId && rt.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var rt in activeTokens)
            rt.RevokedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Password reset successful." });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> Me(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (userId == null) return Unauthorized();
        return Ok(await BuildUserProfileAsync(userId.Value, ct));
    }

    [HttpPut("me")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile([FromBody] UpdateProfileRequest request, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (userId == null) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId.Value, ct);
        if (user == null) return NotFound();

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = request.PhoneNumber?.Trim();
        user.JobTitle = request.JobTitle?.Trim();
        user.PreferredLanguage = string.IsNullOrWhiteSpace(request.PreferredLanguage) ? "en" : request.PreferredLanguage.Trim();
        await _db.SaveChangesAsync(ct);

        return Ok(await BuildUserProfileAsync(user.Id, ct));
    }

    private Guid? GetCurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(sub, out var id) ? id : null;
    }

    private async Task<UserProfileDto> BuildUserProfileAsync(Guid userId, CancellationToken ct)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        var memberships = await _db.OrganizationMembers
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.IsActive)
            .Include(m => m.Organization)
            .Select(m => new OrganizationMembershipDto(m.OrganizationId, m.Organization.Name, m.Organization.Slug, m.Role))
            .ToListAsync(ct);

        return new UserProfileDto(user.Id, user.Email, user.FullName, user.PhoneNumber, user.JobTitle, user.PreferredLanguage, memberships);
    }

    private async Task<string> GenerateUniqueSlugAsync(string orgName, CancellationToken ct)
    {
        var baseSlug = new string(orgName.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        if (string.IsNullOrWhiteSpace(baseSlug)) baseSlug = "org";
        var slug = baseSlug;
        var counter = 1;
        while (await _db.Organizations.AnyAsync(o => o.Slug == slug, ct))
        {
            slug = $"{baseSlug}-{counter++}";
        }
        return slug;
    }
}
