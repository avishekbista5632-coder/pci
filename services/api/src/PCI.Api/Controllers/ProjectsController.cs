using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Projects;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}/projects")]
public class ProjectsController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IAuditService _audit;

    public ProjectsController(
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
    public async Task<ActionResult<IReadOnlyList<ProjectDto>>> List(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var orgMember = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (orgMember == null) return Forbid();

        IQueryable<Project> query = _db.Projects.AsNoTracking();

        if (orgMember.Role is not (OrganizationRole.OrganizationAdmin or OrganizationRole.ComplianceOfficer))
        {
            var assignedProjectIds = _db.ProjectMembers
                .Where(pm => pm.UserId == _tenant.UserId.Value && pm.IsActive)
                .Select(pm => pm.ProjectId);

            query = query.Where(p => assignedProjectIds.Contains(p.Id));
        }

        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => MapProject(p))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost]
    public async Task<ActionResult<ProjectDto>> Create(
        Guid orgId,
        [FromBody] CreateProjectRequest request,
        [FromServices] IValidator<CreateProjectRequest> validator,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var orgMember = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (orgMember == null || !_access.CanManageProject(orgMember.Role))
            return Forbid();

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        if (await _db.Projects.AnyAsync(p => p.Code == normalizedCode, ct))
            return Conflict(new { title = "Conflict", detail = $"Project code '{normalizedCode}' already exists in this organization." });

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var project = new Project
        {
            OrganizationId = orgId,
            Name = request.Name.Trim(),
            Code = normalizedCode,
            ClientOrEmployer = request.ClientOrEmployer.Trim(),
            Contractor = request.Contractor.Trim(),
            Consultant = request.Consultant?.Trim(),
            Location = request.Location.Trim(),
            ProjectType = request.ProjectType,
            ContractNumber = request.ContractNumber.Trim(),
            ContractValue = request.ContractValue,
            Currency = request.Currency.Trim().ToUpperInvariant(),
            StartDate = request.StartDate,
            CompletionDate = request.CompletionDate,
            Status = request.Status
        };
        _db.Projects.Add(project);

        _db.ProjectMembers.Add(new ProjectMember
        {
            OrganizationId = orgId,
            ProjectId = project.Id,
            UserId = _tenant.UserId.Value,
            Role = orgMember.Role
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _audit.LogAsync(orgId, project.Id, _tenant.UserId, _tenant.UserEmail ?? "user",
            "ProjectCreated", nameof(Project), project.Id.ToString(),
            new { project.Name, project.Code, project.ProjectType }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return CreatedAtAction(nameof(GetById), new { orgId, projectId = project.Id }, MapProject(project));
    }

    [HttpGet("{projectId:guid}")]
    public async Task<ActionResult<ProjectDto>> GetById(Guid orgId, Guid projectId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var project = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project == null) return NotFound();

        return Ok(MapProject(project));
    }

    [HttpPut("{projectId:guid}")]
    public async Task<ActionResult<ProjectDto>> Update(
        Guid orgId,
        Guid projectId,
        [FromBody] UpdateProjectRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanManageProject(role.Value))
            return Forbid();

        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project == null) return NotFound();

        project.Name = request.Name.Trim();
        project.Code = request.Code.Trim().ToUpperInvariant();
        project.ClientOrEmployer = request.ClientOrEmployer.Trim();
        project.Contractor = request.Contractor.Trim();
        project.Consultant = request.Consultant?.Trim();
        project.Location = request.Location.Trim();
        project.ProjectType = request.ProjectType;
        project.ContractNumber = request.ContractNumber.Trim();
        project.ContractValue = request.ContractValue;
        project.Currency = request.Currency.Trim().ToUpperInvariant();
        project.StartDate = request.StartDate;
        project.CompletionDate = request.CompletionDate;
        project.Status = request.Status;

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "ProjectUpdated", nameof(Project), project.Id.ToString(),
            new { project.Name, project.Status }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(MapProject(project));
    }

    [HttpDelete("{projectId:guid}")]
    public async Task<IActionResult> SoftDelete(Guid orgId, Guid projectId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role != OrganizationRole.OrganizationAdmin)
            return Forbid();

        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project == null) return NotFound();

        project.IsDeleted = true;
        project.DeletedAt = DateTimeOffset.UtcNow;
        project.DeletedByUserId = _tenant.UserId;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "ProjectDeleted", nameof(Project), project.Id.ToString(),
            null, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return NoContent();
    }

    [HttpGet("{projectId:guid}/members")]
    public async Task<ActionResult<IReadOnlyList<ProjectMemberDto>>> ListMembers(Guid orgId, Guid projectId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var members = await _db.ProjectMembers
            .AsNoTracking()
            .Where(pm => pm.ProjectId == projectId)
            .Include(pm => pm.User)
            .Select(pm => new ProjectMemberDto(pm.Id, pm.UserId, pm.User.Email, pm.User.FullName, pm.Role, pm.IsActive))
            .ToListAsync(ct);

        return Ok(members);
    }

    [HttpPost("{projectId:guid}/members")]
    public async Task<ActionResult<ProjectMemberDto>> AssignMember(
        Guid orgId,
        Guid projectId,
        [FromBody] AssignProjectMemberRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var actorRole = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (actorRole == null || !_access.CanManageProject(actorRole.Value))
            return Forbid();

        var projectExists = await _db.Projects.AnyAsync(p => p.Id == projectId, ct);
        if (!projectExists) return NotFound();

        // Must already belong to the same organization (prevents cross-org injection).
        var orgMember = await _db.OrganizationMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.OrganizationId == orgId && m.UserId == request.UserId && m.IsActive, ct);
        if (orgMember == null)
            return BadRequest(new { title = "Invalid User", detail = "User must be an active member of this organization." });

        var existing = await _db.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == projectId && pm.UserId == request.UserId, ct);
        if (existing != null)
        {
            existing.Role = request.Role;
            existing.IsActive = true;
            await _db.SaveChangesAsync(ct);
            return Ok(new ProjectMemberDto(existing.Id, orgMember.UserId, orgMember.User.Email, orgMember.User.FullName, existing.Role, existing.IsActive));
        }

        var pm = new ProjectMember
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            UserId = request.UserId,
            Role = request.Role
        };
        _db.ProjectMembers.Add(pm);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "ProjectMemberAssigned", nameof(ProjectMember), pm.Id.ToString(),
            new { request.UserId, request.Role }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(new ProjectMemberDto(pm.Id, orgMember.UserId, orgMember.User.Email, orgMember.User.FullName, pm.Role, pm.IsActive));
    }

    private static ProjectDto MapProject(Project p) => new(
        p.Id,
        p.OrganizationId,
        p.Name,
        p.Code,
        p.ClientOrEmployer,
        p.Contractor,
        p.Consultant,
        p.Location,
        p.ProjectType,
        p.ContractNumber,
        p.ContractValue,
        p.Currency,
        p.StartDate,
        p.CompletionDate,
        p.Status,
        p.IsSeededDemo,
        p.CreatedAt,
        p.UpdatedAt);
}
