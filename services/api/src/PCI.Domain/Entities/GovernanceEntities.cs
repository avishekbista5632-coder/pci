using PCI.Domain.Common;
using PCI.Domain.Enums;

namespace PCI.Domain.Entities;

public class AIModelConfiguration : BaseEntity
{
    public Guid? OrganizationId { get; set; }
    public string ProviderName { get; set; } = "OpenAI-Compatible";
    public string BaseUrl { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public decimal InputCostPer1MTokensUsd { get; set; }
    public decimal OutputCostPer1MTokensUsd { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PromptVersion : BaseEntity
{
    public string Purpose { get; set; } = "RequirementExtraction";
    public string VersionTag { get; set; } = "v1.0.0";
    public string SystemPrompt { get; set; } = string.Empty;
    public string OutputSchemaVersion { get; set; } = "1.0";
    public bool IsActive { get; set; } = true;
}

public class Notification : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public NotificationType Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public class AuditLog : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string ActorEmail { get; set; } = "system";
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? DetailsJson { get; set; }
    public string? IpAddress { get; set; }
    public string? CorrelationId { get; set; }
}
