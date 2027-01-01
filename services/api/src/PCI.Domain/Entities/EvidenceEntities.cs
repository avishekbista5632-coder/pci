using PCI.Domain.Common;
using PCI.Domain.Enums;

namespace PCI.Domain.Entities;

public class Evidence : BaseEntity, IProjectScopedEntity, ISoftDeletable
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid RequirementId { get; set; }
    public Requirement Requirement { get; set; } = null!;

    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public Guid DocumentVersionId { get; set; }
    public DocumentVersion DocumentVersion { get; set; } = null!;

    public EvidenceType EvidenceType { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public Guid SubmittedByUserId { get; set; }
    public User SubmittedByUser { get; set; } = null!;
    public DateTimeOffset SubmittedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateOnly? ValidUntilDate { get; set; }

    public EvidenceReviewStatus ReviewStatus { get; set; } = EvidenceReviewStatus.PendingReview;
    public Guid? LatestReviewerUserId { get; set; }
    public DateTimeOffset? LatestReviewedAt { get; set; }
    public string? LatestReviewComments { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }

    public ICollection<EvidenceReview> Reviews { get; set; } = new List<EvidenceReview>();
}

public class EvidenceReview : BaseEntity, IProjectScopedEntity
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid EvidenceId { get; set; }
    public Evidence Evidence { get; set; } = null!;

    public Guid ReviewerUserId { get; set; }
    public User ReviewerUser { get; set; } = null!;
    public EvidenceReviewStatus Decision { get; set; }
    public string? Comments { get; set; }
    public DateTimeOffset ReviewedAt { get; set; } = DateTimeOffset.UtcNow;
}
