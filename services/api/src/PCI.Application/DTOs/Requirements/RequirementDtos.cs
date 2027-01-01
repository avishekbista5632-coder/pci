using PCI.Domain.Enums;

namespace PCI.Application.DTOs.Requirements;

public record CreateRequirementRequest(
    string Title,
    string Description,
    RequirementCategory Category,
    string? ResponsibleRoleLabel,
    string? Frequency,
    List<string>? ExpectedEvidence,
    Guid? SourceDocumentId,
    Guid? SourceDocumentVersionId,
    int? SourcePageNumber,
    string? ClauseReference,
    string? OriginalSourceText,
    DateOnly? DueDate,
    int ReminderDaysBefore = 7,
    bool IsRepeated = false);

public record UpdateRequirementRequest(
    string Title,
    string Description,
    RequirementCategory Category,
    string? ResponsibleRoleLabel,
    string? Frequency,
    List<string>? ExpectedEvidence,
    RequirementStatus Status,
    DateOnly? DueDate,
    int ReminderDaysBefore,
    bool IsRepeated,
    string? ClauseReference);

public record ReviewExtractedRequirementRequest(
    RequirementVerificationStatus Decision,
    string? Notes,
    DateOnly? DueDateOverride);

public record AssignRequirementRequest(
    Guid AssignedToUserId,
    bool IsPrimaryOwner = true);

public record AddRequirementCommentRequest(string Body);

public record RequirementListItemDto(
    Guid Id,
    string RequirementCode,
    string Title,
    RequirementCategory Category,
    Guid? SourceDocumentId,
    string? SourceDocumentTitle,
    int? SourcePageNumber,
    string? ClauseReference,
    string? ResponsiblePersonName,
    DateOnly? DueDate,
    RequirementStatus Status,
    RequirementVerificationStatus VerificationStatus,
    bool IsAiGenerated,
    double? ExtractionConfidence,
    bool IsAmbiguous,
    int EvidenceCount,
    int ApprovedEvidenceCount,
    bool IsSeededDemo,
    DateTimeOffset UpdatedAt);

public record RequirementAssignmentDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string Email,
    bool IsPrimaryOwner);

public record RequirementCommentDto(
    Guid Id,
    Guid AuthorUserId,
    string AuthorName,
    string Body,
    DateTimeOffset CreatedAt);

public record RequirementDetailDto(
    Guid Id,
    Guid ProjectId,
    string RequirementCode,
    string Title,
    string Description,
    RequirementCategory Category,
    string? ResponsibleRoleLabel,
    string? Frequency,
    IReadOnlyList<string> ExpectedEvidence,
    Guid? SourceDocumentId,
    string? SourceDocumentTitle,
    Guid? SourceDocumentVersionId,
    int? SourcePageNumber,
    string? ClauseReference,
    string? OriginalSourceText,
    bool IsAiGenerated,
    double? ExtractionConfidence,
    bool IsAmbiguous,
    string? AiInterpretationNote,
    string? AiModelName,
    string? PromptVersionTag,
    RequirementVerificationStatus VerificationStatus,
    Guid? VerifiedByUserId,
    DateTimeOffset? VerifiedAt,
    string? VerificationNotes,
    RequirementStatus Status,
    DateOnly? DueDate,
    int ReminderDaysBefore,
    bool IsRepeated,
    IReadOnlyList<RequirementAssignmentDto> Assignments,
    IReadOnlyList<RequirementCommentDto> Comments,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
