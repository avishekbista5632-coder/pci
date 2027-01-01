using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PCI.Application.DTOs.Analytics;
using PCI.Application.Interfaces;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}/projects/{projectId:guid}/reports")]
public class ReportsController : ControllerBase
{
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IReportGeneratorService _reports;
    private readonly IAuditService _audit;

    public ReportsController(
        ITenantContext tenant,
        IAccessControlService access,
        IReportGeneratorService reports,
        IAuditService audit)
    {
        _tenant = tenant;
        _access = access;
        _reports = reports;
        _audit = audit;
    }

    [HttpGet("download")]
    public async Task<IActionResult> Download(
        Guid orgId,
        Guid projectId,
        [FromQuery] ReportType reportType = ReportType.ProjectComplianceSummary,
        [FromQuery] ReportFormat format = ReportFormat.Pdf,
        CancellationToken ct = default)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var (bytes, contentType, fileName) = await _reports.GenerateAsync(orgId, projectId, reportType, format, ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "ReportGenerated", "Report", fileName,
            new { reportType, format }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return File(bytes, contentType, fileName);
    }
}
