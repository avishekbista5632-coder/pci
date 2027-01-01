using PCI.Domain.Enums;

namespace PCI.Application.DTOs.Evidence;

public record SubmitEvidenceRequest(
    Guid RequirementId,
    Guid DocumentId,
    Guid? DocumentVersionId,
    EvidenceType EvidenceType,
    string Title,
    string? Notes,
    DateOnly? ValidUntilDate);

public record ReviewEvidenceRequest(
    EvidenceReviewStatus Decision,
    string? Comments);

public record EvidenceReviewDto(
    Guid Id,
    Guid ReviewerUserId,
    string ReviewerName,
    EvidenceReviewStatus Decision,
    string? Comments,
    DateTimeOffset ReviewedAt);

public record EvidenceDto(
    Guid Id,
    Guid ProjectId,
    Guid RequirementId,
    string RequirementCode,
    string RequirementTitle,
    Guid DocumentId,
    string DocumentTitle,
    Guid DocumentVersionId,
    int DocumentVersionNumber,
    EvidenceType EvidenceType,
    string Title,
    string? Notes,
    Guid SubmittedByUserId,
    string SubmittedByName,
    DateTimeOffset SubmittedAt,
    DateOnly? ValidUntilDate,
    EvidenceReviewStatus ReviewStatus,
    Guid? LatestReviewerUserId,
    DateTimeOffset? LatestReviewedAt,
    string? LatestReviewComments,
    IReadOnlyList<EvidenceReviewDto> Reviews);
