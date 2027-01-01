using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Analytics;
using PCI.Application.Interfaces;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}")]
public class AnalyticsAndDeadlinesController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IComplianceAnalyticsService _analytics;

    public AnalyticsAndDeadlinesController(
        PciDbContext db,
        ITenantContext tenant,
        IAccessControlService access,
        IComplianceAnalyticsService analytics)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
        _analytics = analytics;
    }

    [HttpGet("analytics")]
    public async Task<ActionResult<OrgDashboardAnalyticsDto>> GetOrgAnalytics(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var member = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (member == null) return Forbid();

        return Ok(await _analytics.GetOrgAnalyticsAsync(orgId, _tenant.UserId.Value, member.Role, ct: ct));
    }

    [HttpGet("projects/{projectId:guid}/analytics")]
    public async Task<ActionResult<ProjectAnalyticsDto>> GetProjectAnalytics(Guid orgId, Guid projectId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        return Ok(await _analytics.GetProjectAnalyticsAsync(orgId, projectId, ct: ct));
    }

    [HttpPost("projects/{projectId:guid}/deadlines/check-reminders")]
    public async Task<IActionResult> CheckDeadlineReminders(Guid orgId, Guid projectId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value)) return Forbid();

        var created = await _analytics.GenerateDeadlineNotificationsAsync(orgId, projectId, ct: ct);
        return Ok(new { notificationsCreated = created });
    }

    [HttpGet("notifications")]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> GetNotifications(Guid orgId, [FromQuery] bool unreadOnly = false, CancellationToken ct = default)
    {
        if (_tenant.UserId == null) return Unauthorized();

        var query = _db.Notifications
            .AsNoTracking()
            .Where(n => n.OrganizationId == orgId && n.UserId == _tenant.UserId.Value);

        if (unreadOnly)
            query = query.Where(n => !n.IsRead);

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(100)
            .Select(n => new NotificationDto(n.Id, n.ProjectId, n.Type, n.Title, n.Message, n.RelatedEntityType, n.RelatedEntityId, n.IsRead, n.CreatedAt))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost("notifications/{notificationId:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid orgId, Guid notificationId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var notif = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId && n.OrganizationId == orgId && n.UserId == _tenant.UserId.Value, ct);
        if (notif == null) return NotFound();

        notif.IsRead = true;
        notif.ReadAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
