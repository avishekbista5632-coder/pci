using PCI.Domain.Common;
using PCI.Domain.Enums;

namespace PCI.Domain.Entities;

public class Project : BaseEntity, ITenantEntity, ISoftDeletable
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string ClientOrEmployer { get; set; } = string.Empty;
    public string Contractor { get; set; } = string.Empty;
    public string? Consultant { get; set; }
    public string Location { get; set; } = string.Empty;
    public ProjectType ProjectType { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public decimal? ContractValue { get; set; }
    public string Currency { get; set; } = "NPR";
    public DateOnly? StartDate { get; set; }
    public DateOnly? CompletionDate { get; set; }
    public ProjectStatus Status { get; set; } = ProjectStatus.Active;
    public bool IsSeededDemo { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }

    public ICollection<ProjectMember> Members { get; set; } = new List<ProjectMember>();
    public ICollection<Document> Documents { get; set; } = new List<Document>();
    public ICollection<Requirement> Requirements { get; set; } = new List<Requirement>();
}

public class ProjectMember : BaseEntity, IProjectScopedEntity
{
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public OrganizationRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}
