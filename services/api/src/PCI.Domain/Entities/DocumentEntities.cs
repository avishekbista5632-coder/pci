using PCI.Domain.Common;
using PCI.Domain.Enums;

namespace PCI.Domain.Entities;

public class Document : BaseEntity, IProjectScopedEntity, ISoftDeletable
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public DocumentCategory Category { get; set; }
    public int CurrentVersionNumber { get; set; } = 1;
    public Guid? CurrentVersionId { get; set; }
    public bool IsSeededDemo { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }

    public ICollection<DocumentVersion> Versions { get; set; } = new List<DocumentVersion>();
}

public class DocumentVersion : BaseEntity, IProjectScopedEntity, ISoftDeletable
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;

    public int VersionNumber { get; set; } = 1;
    public string OriginalFileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public DocumentFileType FileType { get; set; }
    public long FileSizeBytes { get; set; }
    public string FileHashSha256 { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public int? PageCount { get; set; }
    public ProcessingStatus ProcessingStatus { get; set; } = ProcessingStatus.Uploaded;
    public string? ProcessingError { get; set; }
    public Guid UploadedByUserId { get; set; }
    public User UploadedByUser { get; set; } = null!;

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }

    public ICollection<DocumentExtraction> Extractions { get; set; } = new List<DocumentExtraction>();
    public ICollection<ExtractionJob> ExtractionJobs { get; set; } = new List<ExtractionJob>();
}

public class DocumentExtraction : BaseEntity, IProjectScopedEntity
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DocumentVersionId { get; set; }
    public DocumentVersion DocumentVersion { get; set; } = null!;

    public int PageNumber { get; set; }
    public string ExtractionMethod { get; set; } = "NativePdf"; // NativePdf | Ocr | Docx | Xlsx
    public double? OcrConfidence { get; set; }
    public string ExtractedText { get; set; } = string.Empty;
    public string? LayoutMetadataJson { get; set; }
}

public class ExtractionJob : BaseEntity, IProjectScopedEntity
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DocumentVersionId { get; set; }
    public DocumentVersion DocumentVersion { get; set; } = null!;

    public ExtractionJobType JobType { get; set; }
    public ExtractionJobStatus Status { get; set; } = ExtractionJobStatus.Queued;
    public string IdempotencyKey { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; } = 3;

    public Guid? AIModelConfigurationId { get; set; }
    public AIModelConfiguration? AIModelConfiguration { get; set; }
    public Guid? PromptVersionId { get; set; }
    public PromptVersion? PromptVersion { get; set; }

    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public decimal? EstimatedCostUsd { get; set; }

    public string? ErrorMessage { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
