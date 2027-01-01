using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PCI.Application.DTOs.Analytics;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;

namespace PCI.Infrastructure.Services;

public interface IComplianceAnalyticsService
{
    Task<ProjectAnalyticsDto> GetProjectAnalyticsAsync(Guid orgId, Guid projectId, DateOnly? asOfDate = null, CancellationToken ct = default);
    Task<OrgDashboardAnalyticsDto> GetOrgAnalyticsAsync(Guid orgId, Guid userId, OrganizationRole orgRole, DateOnly? asOfDate = null, CancellationToken ct = default);
    Task<int> GenerateDeadlineNotificationsAsync(Guid orgId, Guid projectId, DateOnly? asOfDate = null, CancellationToken ct = default);
}

public class ComplianceAnalyticsService : IComplianceAnalyticsService
{
    public const string ComplianceFormulaText =
        "Approved applicable requirements / Total applicable human-approved requirements × 100 (AI confidence scores excluded)";

    private readonly PciDbContext _db;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<ComplianceAnalyticsService> _logger;

    public ComplianceAnalyticsService(
        PciDbContext db,
        IEmailSender emailSender,
        ILogger<ComplianceAnalyticsService> logger)
    {
        _db = db;
        _emailSender = emailSender;
        _logger = logger;
    }

    public static bool IsRequirementOverdue(Requirement r, DateOnly today) =>
        r.DueDate.HasValue &&
        r.DueDate.Value < today &&
        r.Status is not (RequirementStatus.Approved or RequirementStatus.NotApplicable);

    public async Task<ProjectAnalyticsDto> GetProjectAnalyticsAsync(
        Guid orgId,
        Guid projectId,
        DateOnly? asOfDate = null,
        CancellationToken ct = default)
    {
        var today = asOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var project = await _db.Projects
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == orgId && p.Id == projectId, ct)
            ?? throw new KeyNotFoundException("Project not found.");

        // Only human-approved requirements enter the active Compliance Register; pending AI candidates are counted separately.
        var allReqs = await _db.Requirements
            .AsNoTracking()
            .Where(r => r.OrganizationId == orgId && r.ProjectId == projectId)
            .Include(r => r.Assignments).ThenInclude(a => a.AssignedToUser)
            .ToListAsync(ct);

        var awaitingAiReview = allReqs.Count(r => r.VerificationStatus == RequirementVerificationStatus.PendingHumanReview);
        var activeReqs = allReqs
            .Where(r => r.VerificationStatus == RequirementVerificationStatus.HumanApproved)
            .ToList();

        var applicableReqs = activeReqs
            .Where(r => r.Status != RequirementStatus.NotApplicable)
            .ToList();

        var approvedCount = applicableReqs.Count(r => r.Status == RequirementStatus.Approved);
        var overdueCount = applicableReqs.Count(r => IsRequirementOverdue(r, today) || r.Status == RequirementStatus.Overdue);

        var evidenceCounts = await _db.Evidence
            .AsNoTracking()
            .Where(e => e.OrganizationId == orgId && e.ProjectId == projectId)
            .GroupBy(e => e.ReviewStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var pendingEvidence = evidenceCounts.FirstOrDefault(x => x.Status == EvidenceReviewStatus.PendingReview)?.Count ?? 0;
        var rejectedEvidence = evidenceCounts.FirstOrDefault(x => x.Status == EvidenceReviewStatus.Rejected)?.Count ?? 0;

        var reqsAwaitingEvidenceReview = await _db.Evidence
            .AsNoTracking()
            .Where(e => e.OrganizationId == orgId && e.ProjectId == projectId && e.ReviewStatus == EvidenceReviewStatus.PendingReview)
            .Select(e => e.RequirementId)
            .Distinct()
            .CountAsync(ct);

        var completionPct = applicableReqs.Count == 0
            ? 0.0
            : Math.Round((double)approvedCount / applicableReqs.Count * 100.0, 2);

        var categoryBreakdown = Enum.GetValues<RequirementCategory>()
            .Select(cat =>
            {
                var catItems = applicableReqs.Where(r => r.Category == cat).ToList();
                var catApproved = catItems.Count(r => r.Status == RequirementStatus.Approved);
                var catOverdue = catItems.Count(r => IsRequirementOverdue(r, today) || r.Status == RequirementStatus.Overdue);
                var catPending = catItems.Count - catApproved;
                var pct = catItems.Count == 0 ? 0.0 : Math.Round((double)catApproved / catItems.Count * 100.0, 2);
                return new CategoryComplianceDto(cat, catItems.Count, catApproved, catPending, catOverdue, pct);
            })
            .Where(c => c.TotalApplicable > 0)
            .ToList();

        var deadlines = applicableReqs
            .Where(r => r.DueDate.HasValue && r.Status is not (RequirementStatus.Approved or RequirementStatus.NotApplicable))
            .OrderBy(r => r.DueDate!.Value)
            .Select(r =>
            {
                var days = r.DueDate!.Value.DayNumber - today.DayNumber;
                var owner = r.Assignments.FirstOrDefault(a => a.IsPrimaryOwner)?.AssignedToUser.FullName
                            ?? r.Assignments.FirstOrDefault()?.AssignedToUser.FullName;
                return new DeadlineItemDto(
                    r.Id, r.RequirementCode, r.Title, r.Category, r.DueDate.Value,
                    days, days < 0, r.IsRepeated, r.Status, owner);
            })
            .ToList();

        return new ProjectAnalyticsDto(
            project.Id,
            project.Name,
            project.Code,
            activeReqs.Count,
            applicableReqs.Count,
            approvedCount,
            pendingEvidence,
            rejectedEvidence,
            overdueCount,
            awaitingAiReview + reqsAwaitingEvidenceReview,
            completionPct,
            ComplianceFormulaText,
            categoryBreakdown,
            deadlines);
    }

    public async Task<OrgDashboardAnalyticsDto> GetOrgAnalyticsAsync(
        Guid orgId,
        Guid userId,
        OrganizationRole orgRole,
        DateOnly? asOfDate = null,
        CancellationToken ct = default)
    {
        var today = asOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        IQueryable<Project> projectQuery = _db.Projects.AsNoTracking().Where(p => p.OrganizationId == orgId);
        if (orgRole is not (OrganizationRole.OrganizationAdmin or OrganizationRole.ComplianceOfficer))
        {
            var assigned = _db.ProjectMembers
                .Where(pm => pm.OrganizationId == orgId && pm.UserId == userId && pm.IsActive)
                .Select(pm => pm.ProjectId);
            projectQuery = projectQuery.Where(p => assigned.Contains(p.Id));
        }

        var projects = await projectQuery.OrderBy(p => p.Name).ToListAsync(ct);
        var comparisons = new List<OrgProjectComparisonDto>();
        var allDeadlines = new List<DeadlineItemDto>();

        int totalReqs = 0, totalApplicable = 0, totalApproved = 0, totalPendingEv = 0, totalRejectedEv = 0, totalOverdue = 0, totalAwaiting = 0;

        foreach (var proj in projects)
        {
            var pa = await GetProjectAnalyticsAsync(orgId, proj.Id, today, ct);
            totalReqs += pa.TotalRequirements;
            totalApplicable += pa.TotalApplicableRequirements;
            totalApproved += pa.ApprovedRequirements;
            totalPendingEv += pa.PendingEvidenceCount;
            totalRejectedEv += pa.RejectedEvidenceCount;
            totalOverdue += pa.OverdueRequirements;
            totalAwaiting += pa.RequirementsAwaitingReview;

            comparisons.Add(new OrgProjectComparisonDto(
                proj.Id, proj.Name, proj.Code, proj.ProjectType,
                pa.TotalApplicableRequirements, pa.ApprovedRequirements, pa.OverdueRequirements, pa.ComplianceCompletionPercentage));
            allDeadlines.AddRange(pa.UpcomingDeadlines);
        }

        var overallPct = totalApplicable == 0 ? 0.0 : Math.Round((double)totalApproved / totalApplicable * 100.0, 2);

        return new OrgDashboardAnalyticsDto(
            orgId,
            projects.Count,
            totalReqs,
            totalApproved,
            totalPendingEv,
            totalRejectedEv,
            totalOverdue,
            totalAwaiting,
            overallPct,
            comparisons,
            allDeadlines.OrderBy(d => d.DueDate).Take(25).ToList());
    }

    public async Task<int> GenerateDeadlineNotificationsAsync(
        Guid orgId,
        Guid projectId,
        DateOnly? asOfDate = null,
        CancellationToken ct = default)
    {
        var today = asOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var reqs = await _db.Requirements
            .Where(r => r.OrganizationId == orgId
                        && r.ProjectId == projectId
                        && r.VerificationStatus == RequirementVerificationStatus.HumanApproved
                        && r.DueDate.HasValue
                        && r.Status != RequirementStatus.Approved
                        && r.Status != RequirementStatus.NotApplicable)
            .Include(r => r.Assignments).ThenInclude(a => a.AssignedToUser)
            .ToListAsync(ct);

        int created = 0;
        var pendingEmails = new List<EmailMessage>();
        foreach (var r in reqs)
        {
            var daysRemaining = r.DueDate!.Value.DayNumber - today.DayNumber;
            NotificationType? notifType = null;
            string title = string.Empty;
            string message = string.Empty;

            if (daysRemaining < 0)
            {
                if (r.Status != RequirementStatus.Overdue)
                    r.Status = RequirementStatus.Overdue;

                notifType = NotificationType.RequirementOverdue;
                title = $"Overdue requirement: {r.RequirementCode}";
                message = $"'{r.Title}' was due on {r.DueDate:yyyy-MM-dd} ({Math.Abs(daysRemaining)} day(s) overdue).";
            }
            else if (daysRemaining <= r.ReminderDaysBefore)
            {
                notifType = NotificationType.DeadlineUpcoming;
                title = $"Upcoming deadline: {r.RequirementCode}";
                message = $"'{r.Title}' is due on {r.DueDate:yyyy-MM-dd} ({daysRemaining} day(s) remaining).";
            }

            if (notifType == null) continue;

            var targetAssignments = r.Assignments
                .GroupBy(a => a.AssignedToUserId)
                .Select(g => g.First())
                .ToList();
            if (targetAssignments.Count == 0) continue;

            foreach (var assignment in targetAssignments)
            {
                var uid = assignment.AssignedToUserId;
                var recentCutoff = DateTimeOffset.UtcNow.AddHours(-24);
                var alreadySent = await _db.Notifications.AnyAsync(n =>
                    n.OrganizationId == orgId &&
                    n.UserId == uid &&
                    n.RelatedEntityId == r.Id &&
                    n.Type == notifType &&
                    n.CreatedAt >= recentCutoff, ct);

                if (alreadySent) continue;

                _db.Notifications.Add(new Notification
                {
                    OrganizationId = orgId,
                    ProjectId = projectId,
                    UserId = uid,
                    Type = notifType.Value,
                    Title = title,
                    Message = message,
                    RelatedEntityType = nameof(Requirement),
                    RelatedEntityId = r.Id
                });
                created++;

                if (assignment.AssignedToUser != null && !string.IsNullOrWhiteSpace(assignment.AssignedToUser.Email))
                {
                    pendingEmails.Add(new EmailMessage(
                        assignment.AssignedToUser.Email,
                        assignment.AssignedToUser.FullName,
                        $"[PCI] {title}",
                        $"Hello {assignment.AssignedToUser.FullName},\n\n{message}\n\nPlease log in to Project Compliance Intelligence to review and submit evidence."));
                }
            }
        }

        await _db.SaveChangesAsync(ct);

        foreach (var email in pendingEmails)
        {
            try
            {
                await _emailSender.SendAsync(email, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send deadline reminder email to {Recipient}.", email.ToEmail);
            }
        }

        return created;
    }
}
