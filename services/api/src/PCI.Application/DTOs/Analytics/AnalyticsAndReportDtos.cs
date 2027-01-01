using PCI.Domain.Enums;

namespace PCI.Application.DTOs.Analytics;

public record CategoryComplianceDto(
    RequirementCategory Category,
    int TotalApplicable,
    int Approved,
    int PendingOrInProgress,
    int Overdue,
    double CompletionPercentage);

public record DeadlineItemDto(
    Guid RequirementId,
    string RequirementCode,
    string Title,
    RequirementCategory Category,
    DateOnly DueDate,
    int DaysRemaining,
    bool IsOverdue,
    bool IsRepeated,
    RequirementStatus Status,
    string? AssignedToName);

public record ProjectAnalyticsDto(
    Guid ProjectId,
    string ProjectName,
    string ProjectCode,
    int TotalRequirements,
    int TotalApplicableRequirements,
    int ApprovedRequirements,
    int PendingEvidenceCount,
    int RejectedEvidenceCount,
    int OverdueRequirements,
    int RequirementsAwaitingReview,
    double ComplianceCompletionPercentage,
    string FormulaDescription,
    IReadOnlyList<CategoryComplianceDto> CategoryBreakdown,
    IReadOnlyList<DeadlineItemDto> UpcomingDeadlines);

public record OrgProjectComparisonDto(
    Guid ProjectId,
    string ProjectName,
    string ProjectCode,
    ProjectType ProjectType,
    int TotalApplicableRequirements,
    int ApprovedRequirements,
    int OverdueRequirements,
    double ComplianceCompletionPercentage);

public record OrgDashboardAnalyticsDto(
    Guid OrganizationId,
    int TotalProjects,
    int TotalRequirements,
    int ApprovedRequirements,
    int PendingEvidenceCount,
    int RejectedEvidenceCount,
    int OverdueRequirements,
    int RequirementsAwaitingReview,
    double OverallCompliancePercentage,
    IReadOnlyList<OrgProjectComparisonDto> ProjectComparison,
    IReadOnlyList<DeadlineItemDto> UpcomingDeadlines);

public record NotificationDto(
    Guid Id,
    Guid? ProjectId,
    NotificationType Type,
    string Title,
    string Message,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    bool IsRead,
    DateTimeOffset CreatedAt);

public enum ReportType
{
    ProjectComplianceSummary = 1,
    OutstandingRequirements = 2,
    OverdueRequirements = 3,
    EvidenceSubmissionReport = 4,
    QualityDocumentationReport = 5,
    RequirementSourceTraceability = 6,
    AuditHistory = 7
}

public enum ReportFormat
{
    Pdf = 1,
    Excel = 2
}
