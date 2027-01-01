using PCI.Domain.Enums;

namespace PCI.Application.DTOs.Documents;

public record DocumentDto(
    Guid Id,
    Guid OrganizationId,
    Guid ProjectId,
    string Title,
    DocumentCategory Category,
    int CurrentVersionNumber,
    Guid? CurrentVersionId,
    DocumentFileType? LatestFileType,
    ProcessingStatus? LatestProcessingStatus,
    string? LatestFileName,
    long? LatestFileSizeBytes,
    string? LatestFileHashSha256,
    int? LatestPageCount,
    bool IsSeededDemo,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record DocumentVersionDto(
    Guid Id,
    Guid DocumentId,
    int VersionNumber,
    string OriginalFileName,
    string MimeType,
    DocumentFileType FileType,
    long FileSizeBytes,
    string FileHashSha256,
    int? PageCount,
    ProcessingStatus ProcessingStatus,
    string? ProcessingError,
    Guid UploadedByUserId,
    string UploadedByName,
    DateTimeOffset CreatedAt);

public record ExtractionJobDto(
    Guid Id,
    Guid DocumentVersionId,
    ExtractionJobType JobType,
    ExtractionJobStatus Status,
    int AttemptCount,
    int? InputTokens,
    int? OutputTokens,
    decimal? EstimatedCostUsd,
    string? ErrorMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt);

public record DocumentDetailDto(
    DocumentDto Document,
    IReadOnlyList<DocumentVersionDto> Versions,
    IReadOnlyList<ExtractionJobDto> Jobs);

public record DocumentUploadResponse(
    DocumentDto Document,
    DocumentVersionDto Version,
    Guid ExtractionJobId,
    bool IsDuplicateHashInProject,
    Guid? DuplicateOfDocumentId);

public record DocumentExtractionPageDto(
    Guid Id,
    int PageNumber,
    string ExtractionMethod,
    double? OcrConfidence,
    string ExtractedText,
    string? LayoutMetadataJson);
