using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;

namespace PCI.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly PciDbContext _db;

    public AuditService(PciDbContext db)
    {
        _db = db;
    }

    public async Task LogAsync(
        Guid organizationId,
        Guid? projectId,
        Guid? actorUserId,
        string actorEmail,
        string action,
        string entityType,
        string entityId,
        object? details = null,
        string? ipAddress = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
    {
        var entry = new AuditLog
        {
            OrganizationId = organizationId,
            ProjectId = projectId,
            ActorUserId = actorUserId,
            ActorEmail = actorEmail,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            DetailsJson = details == null ? null : JsonSerializer.Serialize(details),
            IpAddress = ipAddress,
            CorrelationId = correlationId
        };

        _db.AuditLogs.Add(entry);
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public interface IAccessControlService
{
    Task<OrganizationMember?> GetOrgMembershipAsync(Guid organizationId, Guid userId, CancellationToken ct = default);
    Task<OrganizationRole?> GetEffectiveProjectRoleAsync(Guid organizationId, Guid projectId, Guid userId, CancellationToken ct = default);
    bool CanManageOrganization(OrganizationRole role);
    bool CanManageProject(OrganizationRole role);
    bool CanUploadDocuments(OrganizationRole role);
    bool CanReviewRequirementsAndEvidence(OrganizationRole role);
    bool CanSubmitEvidence(OrganizationRole role);
}

public class AccessControlService : IAccessControlService
{
    private readonly PciDbContext _db;

    public AccessControlService(PciDbContext db)
    {
        _db = db;
    }

    public Task<OrganizationMember?> GetOrgMembershipAsync(Guid organizationId, Guid userId, CancellationToken ct = default)
    {
        return _db.OrganizationMembers
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == userId && m.IsActive, ct);
    }

    public async Task<OrganizationRole?> GetEffectiveProjectRoleAsync(Guid organizationId, Guid projectId, Guid userId, CancellationToken ct = default)
    {
        var orgMember = await GetOrgMembershipAsync(organizationId, userId, ct);
        if (orgMember is null) return null;

        // Organization Admins have full project governance inside their own org only.
        if (orgMember.Role == OrganizationRole.OrganizationAdmin)
            return OrganizationRole.OrganizationAdmin;

        var projectMember = await _db.ProjectMembers
            .AsNoTracking()
            .FirstOrDefaultAsync(pm => pm.OrganizationId == organizationId && pm.ProjectId == projectId && pm.UserId == userId && pm.IsActive, ct);

        if (projectMember != null)
            return projectMember.Role;

        // Compliance Officers at org level have read/review visibility across org projects if not overridden.
        if (orgMember.Role == OrganizationRole.ComplianceOfficer)
            return OrganizationRole.ComplianceOfficer;

        return null;
    }

    public bool CanManageOrganization(OrganizationRole role) =>
        role == OrganizationRole.OrganizationAdmin;

    public bool CanManageProject(OrganizationRole role) =>
        role is OrganizationRole.OrganizationAdmin or OrganizationRole.ProjectManager;

    public bool CanUploadDocuments(OrganizationRole role) =>
        role is OrganizationRole.OrganizationAdmin
            or OrganizationRole.ProjectManager
            or OrganizationRole.ComplianceOfficer
            or OrganizationRole.QualityEngineer
            or OrganizationRole.SiteEngineer;

    public bool CanReviewRequirementsAndEvidence(OrganizationRole role) =>
        role is OrganizationRole.OrganizationAdmin
            or OrganizationRole.ProjectManager
            or OrganizationRole.ComplianceOfficer
            or OrganizationRole.QualityEngineer;

    public bool CanSubmitEvidence(OrganizationRole role) =>
        role is OrganizationRole.OrganizationAdmin
            or OrganizationRole.ProjectManager
            or OrganizationRole.ComplianceOfficer
            or OrganizationRole.QualityEngineer
            or OrganizationRole.SiteEngineer;
}
