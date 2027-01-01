namespace PCI.Application.Interfaces;

public interface ITenantContext
{
    Guid? OrganizationId { get; }
    Guid? UserId { get; }
    string? UserEmail { get; }
    bool IsAuthenticated { get; }
    void SetContext(Guid? organizationId, Guid? userId, string? userEmail);
}

public interface IAuditService
{
    Task LogAsync(
        Guid organizationId,
        Guid? projectId,
        Guid? actorUserId,
        string actorEmail,
        string action,
        string entityType,
        string entityId,
        object? details = null,
        string? ipAddress = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default);
}

public interface IObjectStorageService
{
    Task<string> UploadAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken = default);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default);
}

public interface IMalwareScanner
{
    Task<MalwareScanResult> ScanAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
}

public record MalwareScanResult(bool IsClean, string ScannerName, string? ThreatName = null);

public record EmailMessage(
    string ToEmail,
    string ToName,
    string Subject,
    string PlainTextBody,
    string? HtmlBody = null);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
