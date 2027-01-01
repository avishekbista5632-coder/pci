using PCI.Application.Interfaces;

namespace PCI.Infrastructure.Security;

public class TenantContext : ITenantContext
{
    public Guid? OrganizationId { get; private set; }
    public Guid? UserId { get; private set; }
    public string? UserEmail { get; private set; }
    public bool IsAuthenticated => UserId.HasValue;

    public void SetContext(Guid? organizationId, Guid? userId, string? userEmail)
    {
        OrganizationId = organizationId;
        UserId = userId;
        UserEmail = userEmail;
    }
}
