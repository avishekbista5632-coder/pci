using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

public record UpsertAiModelRequest(
    string ProviderName,
    string BaseUrl,
    string ModelName,
    decimal InputCostPer1MTokensUsd,
    decimal OutputCostPer1MTokensUsd,
    bool IsActive = true);

public record CreatePromptVersionRequest(
    string Purpose,
    string VersionTag,
    string SystemPrompt,
    string OutputSchemaVersion = "1.0");

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}/ai")]
public class AiSettingsController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;

    public AiSettingsController(PciDbContext db, ITenantContext tenant, IAccessControlService access)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
    }

    [HttpGet("models")]
    public async Task<IActionResult> ListModels(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var member = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (member == null) return Forbid();

        var models = await _db.AIModelConfigurations
            .AsNoTracking()
            .Where(m => m.OrganizationId == null || m.OrganizationId == orgId)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync(ct);
        return Ok(models);
    }

    [HttpPost("models")]
    public async Task<IActionResult> CreateModel(Guid orgId, [FromBody] UpsertAiModelRequest request, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var member = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (member == null || member.Role != OrganizationRole.OrganizationAdmin) return Forbid();

        var cfg = new AIModelConfiguration
        {
            OrganizationId = orgId,
            ProviderName = request.ProviderName.Trim(),
            BaseUrl = request.BaseUrl.Trim(),
            ModelName = request.ModelName.Trim(),
            InputCostPer1MTokensUsd = request.InputCostPer1MTokensUsd,
            OutputCostPer1MTokensUsd = request.OutputCostPer1MTokensUsd,
            IsActive = request.IsActive
        };
        _db.AIModelConfigurations.Add(cfg);
        await _db.SaveChangesAsync(ct);
        return Ok(cfg);
    }

    [HttpGet("prompts")]
    public async Task<IActionResult> ListPrompts(Guid orgId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var member = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (member == null) return Forbid();

        var prompts = await _db.PromptVersions.AsNoTracking().OrderByDescending(p => p.CreatedAt).ToListAsync(ct);
        return Ok(prompts);
    }

    [HttpPost("prompts")]
    public async Task<IActionResult> CreatePrompt(Guid orgId, [FromBody] CreatePromptVersionRequest request, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var member = await _access.GetOrgMembershipAsync(orgId, _tenant.UserId.Value, ct);
        if (member == null || member.Role != OrganizationRole.OrganizationAdmin) return Forbid();

        var pv = new PromptVersion
        {
            Purpose = request.Purpose.Trim(),
            VersionTag = request.VersionTag.Trim(),
            SystemPrompt = request.SystemPrompt,
            OutputSchemaVersion = request.OutputSchemaVersion,
            IsActive = true
        };
        _db.PromptVersions.Add(pv);
        await _db.SaveChangesAsync(ct);
        return Ok(pv);
    }
}
