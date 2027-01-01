using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Organizations;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs")]
public class OrganizationsController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IAuditService _audit;

    public OrganizationsController(
        PciDbContext db,
        ITenantContext tenant,
        IAccessControlService access,
        IAuditService audit)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrganizationDto>>> List(CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();

        var orgs = await _db.OrganizationMembers
            .AsNoTracking()
            .Where(m => m.UserId == _tenant.UserId.Value && m.IsActive)
            .Include(m => m.Organization)
            .Select(m => new OrganizationDto(
                m.OrganizationId,
                m.Organization.Name,
                m.Organization.Slug,
                m.Organization.RegistrationNumber,
                m.Organization.Country,
                m.Organization.PreferredLocale,
                m.Role,
                m.Organization.CreatedAt))
            .ToListAsync(ct);

        return Ok(orgs);
    }

    [HttpPost]
    public async Task<ActionResult<OrganizationDto>> Create(
        [FromBody] CreateOrganizationRequest request,
        [FromServices] IValidator<CreateOrganizationRequest> validator,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var baseSlug = new string(request.Name.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        if (string.IsNullOrWhiteSpace(baseSlug)) baseSlug = "org";
        var slug = baseSlug;
        var i = 1;
        while (await _db.Organizations.AnyAsync(o => o.Slug == slug, ct))
            slug = $"{baseSlug}-{i++}";

        var org = new Organization
        {
            Name = request.Name.Trim(),
            Slug = slug,
            RegistrationNumber = request.RegistrationNumber?.Trim(),
            Country = request.Country.Trim(),
            PreferredLocale = request.PreferredLocale.Trim()
        };
        _db.Organizations.Add(org);

        _db.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = org.Id,
            UserId = _tenant.UserId.Value,
            Role = OrganizationRole.OrganizationAdmin
        });

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(org.Id, null, _tenant.UserId, _tenant.UserEmail ?? "user",
            "OrganizationCreated", nameof(Organization), org.Id.ToString(),
            new { org.Name, org.Slug }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        var dto = new OrganizationDto(org.Id, org.Name, org.Slug, org.RegistrationNumber, org.Country, org.PreferredLocale, OrganizationRole.OrganizationAdmin, org.CreatedAt);
        return CreatedAtAction(nameof(GetById), new { orgId = org.Id }, dto);
    }

    [HttpGet("{orgId:guid}")]
    public async Task<ActionResult<OrganizationDto>> GetById(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var membership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (membership == null) return Forbid();

        var org = await _db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orgId, ct);
        if (org == null) return NotFound();

        return Ok(new OrganizationDto(org.Id, org.Name, org.Slug, org.RegistrationNumber, org.Country, org.PreferredLocale, membership.Role, org.CreatedAt));
    }

    [HttpPut("{orgId:guid}")]
    public async Task<ActionResult<OrganizationDto>> Update(
        Guid orgId,
        [FromBody] UpdateOrganizationRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var membership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (membership == null || !_access.CanManageOrganization(membership.Role))
            return Forbid();

        var org = await _db.Organizations.FirstOrDefaultAsync(o => o.Id == orgId, ct);
        if (org == null) return NotFound();

        org.Name = request.Name.Trim();
        org.RegistrationNumber = request.RegistrationNumber?.Trim();
        org.Country = request.Country.Trim();
        org.PreferredLocale = request.PreferredLocale.Trim();
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, null, _tenant.UserId, _tenant.UserEmail ?? "user",
            "OrganizationUpdated", nameof(Organization), org.Id.ToString(),
            new { org.Name, org.Country }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(new OrganizationDto(org.Id, org.Name, org.Slug, org.RegistrationNumber, org.Country, org.PreferredLocale, membership.Role, org.CreatedAt));
    }

    [HttpGet("{orgId:guid}/members")]
    public async Task<ActionResult<IReadOnlyList<OrganizationMemberDto>>> ListMembers(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var membership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (membership == null) return Forbid();

        var members = await _db.OrganizationMembers
            .AsNoTracking()
            .Where(m => m.OrganizationId == orgId)
            .Include(m => m.User)
            .OrderBy(m => m.User.FullName)
            .Select(m => new OrganizationMemberDto(
                m.Id, m.UserId, m.User.Email, m.User.FullName, m.User.JobTitle, m.Role, m.IsActive, m.CreatedAt))
            .ToListAsync(ct);

        return Ok(members);
    }

    [HttpPost("{orgId:guid}/members")]
    public async Task<ActionResult<OrganizationMemberDto>> AddMember(
        Guid orgId,
        [FromBody] AddOrganizationMemberRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var actorMembership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (actorMembership == null || !_access.CanManageOrganization(actorMembership.Role))
            return Forbid();

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);
        if (user == null)
            return NotFound(new { title = "User Not Found", detail = "User must register before being added to an organization." });

        var existing = await _db.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == orgId && m.UserId == user.Id, ct);
        if (existing != null)
            return Conflict(new { title = "Conflict", detail = "User is already a member of this organization." });

        var member = new OrganizationMember
        {
            OrganizationId = orgId,
            UserId = user.Id,
            Role = request.Role
        };
        _db.OrganizationMembers.Add(member);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, null, _tenant.UserId, _tenant.UserEmail ?? "user",
            "OrganizationMemberAdded", nameof(OrganizationMember), member.Id.ToString(),
            new { user.Email, request.Role }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(new OrganizationMemberDto(member.Id, user.Id, user.Email, user.FullName, user.JobTitle, member.Role, member.IsActive, member.CreatedAt));
    }

    [HttpPatch("{orgId:guid}/members/{memberId:guid}/role")]
    public async Task<IActionResult> UpdateMemberRole(
        Guid orgId,
        Guid memberId,
        [FromBody] UpdateMemberRoleRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var actorMembership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (actorMembership == null || !_access.CanManageOrganization(actorMembership.Role))
            return Forbid();

        var member = await _db.OrganizationMembers.FirstOrDefaultAsync(m => m.OrganizationId == orgId && m.Id == memberId, ct);
        if (member == null) return NotFound();

        member.Role = request.Role;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, null, _tenant.UserId, _tenant.UserEmail ?? "user",
            "OrganizationMemberRoleUpdated", nameof(OrganizationMember), member.Id.ToString(),
            new { request.Role }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return NoContent();
    }

    [HttpGet("{orgId:guid}/audit-logs")]
    public async Task<IActionResult> GetAuditLogs(Guid orgId, [FromQuery] Guid? projectId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var actorMembership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (actorMembership == null || actorMembership.Role is not (OrganizationRole.OrganizationAdmin or OrganizationRole.ComplianceOfficer))
            return Forbid();

        var safeLimit = Math.Clamp(limit, 1, 500);
        var query = _db.AuditLogs.AsNoTracking().Where(a => a.OrganizationId == orgId);
        if (projectId.HasValue)
            query = query.Where(a => a.ProjectId == projectId.Value);

        var logs = await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(safeLimit)
            .Select(a => new
            {
                a.Id,
                a.ProjectId,
                a.ActorUserId,
                a.ActorEmail,
                a.Action,
                a.EntityType,
                a.EntityId,
                a.DetailsJson,
                a.CorrelationId,
                a.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(logs);
    }

    [HttpPost("{orgId:guid}/seed-demo")]
    public async Task<IActionResult> SeedDemo(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var actorMembership = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (actorMembership == null || !_access.CanManageOrganization(actorMembership.Role))
            return Forbid();

        await DemoSeedService.SeedOrgDemoAsync(_db, orgId, _tenant.UserId.Value, ct);
        return Ok(new { message = "Clearly labeled demo infrastructure project seeded." });
    }
}
