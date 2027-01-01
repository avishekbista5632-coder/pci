using PCI.Domain.Common;
using PCI.Domain.Enums;

namespace PCI.Domain.Entities;

public class Requirement : BaseEntity, IProjectScopedEntity, ISoftDeletable
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string RequirementCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public RequirementCategory Category { get; set; }
    public string? ResponsibleRoleLabel { get; set; }
    public string? Frequency { get; set; } // Once | Monthly | Weekly | Per-Lot | Ongoing
    public string? ExpectedEvidenceJson { get; set; }

    // Source traceability (never fabricated)
    public Guid? SourceDocumentId { get; set; }
    public Document? SourceDocument { get; set; }
    public Guid? SourceDocumentVersionId { get; set; }
    public DocumentVersion? SourceDocumentVersion { get; set; }
    public int? SourcePageNumber { get; set; }
    public string? ClauseReference { get; set; }
    public string? OriginalSourceText { get; set; }

    // AI extraction & human review separation
    public bool IsAiGenerated { get; set; }
    public double? ExtractionConfidence { get; set; }
    public bool IsAmbiguous { get; set; }
    public string? AiInterpretationNote { get; set; }
    public string? AiModelName { get; set; }
    public string? PromptVersionTag { get; set; }
    public RequirementVerificationStatus VerificationStatus { get; set; } = RequirementVerificationStatus.PendingHumanReview;
    public Guid? VerifiedByUserId { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? VerificationNotes { get; set; }

    // Compliance register tracking
    public RequirementStatus Status { get; set; } = RequirementStatus.NotStarted;
    public DateOnly? DueDate { get; set; }
    public int ReminderDaysBefore { get; set; } = 7;
    public bool IsRepeated { get; set; }
    public bool IsSeededDemo { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }

    public ICollection<RequirementAssignment> Assignments { get; set; } = new List<RequirementAssignment>();
    public ICollection<RequirementComment> Comments { get; set; } = new List<RequirementComment>();
    public ICollection<Evidence> EvidenceItems { get; set; } = new List<Evidence>();
}

public class RequirementAssignment : BaseEntity, IProjectScopedEntity
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid RequirementId { get; set; }
    public Requirement Requirement { get; set; } = null!;
    public Guid AssignedToUserId { get; set; }
    public User AssignedToUser { get; set; } = null!;
    public Guid AssignedByUserId { get; set; }
    public bool IsPrimaryOwner { get; set; } = true;
}

public class RequirementComment : BaseEntity, IProjectScopedEntity, ISoftDeletable
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid RequirementId { get; set; }
    public Requirement Requirement { get; set; } = null!;
    public Guid AuthorUserId { get; set; }
    public User AuthorUser { get; set; } = null!;
    public string Body { get; set; } = string.Empty;

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }
}
