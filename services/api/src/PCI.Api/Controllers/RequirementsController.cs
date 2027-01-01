using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Requirements;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}/projects/{projectId:guid}/requirements")]
public class RequirementsController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IAuditService _audit;

    public RequirementsController(
        PciDbContext db,
        ITenantContext tenant,
        IAccessControlService access,
        IAuditService audit)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RequirementListItemDto>>> List(
        Guid orgId,
        Guid projectId,
        [FromQuery] RequirementCategory? category,
        [FromQuery] RequirementStatus? status,
        [FromQuery] RequirementVerificationStatus? verificationStatus,
        [FromQuery] bool? overdueOnly,
        [FromQuery] Guid? assignedToUserId,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var query = _db.Requirements
            .AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .Include(r => r.SourceDocument)
            .Include(r => r.Assignments).ThenInclude(a => a.AssignedToUser)
            .Include(r => r.EvidenceItems)
            .AsQueryable();

        if (category.HasValue)
            query = query.Where(r => r.Category == category.Value);
        if (status.HasValue)
            query = query.Where(r => r.Status == status.Value);
        if (verificationStatus.HasValue)
            query = query.Where(r => r.VerificationStatus == verificationStatus.Value);
        if (assignedToUserId.HasValue)
            query = query.Where(r => r.Assignments.Any(a => a.AssignedToUserId == assignedToUserId.Value));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(r =>
                r.Title.ToLower().Contains(term) ||
                r.RequirementCode.ToLower().Contains(term) ||
                (r.ClauseReference != null && r.ClauseReference.ToLower().Contains(term)));
        }

        var items = await query.OrderBy(r => r.RequirementCode).ToListAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (overdueOnly == true)
            items = items.Where(r => ComplianceAnalyticsService.IsRequirementOverdue(r, today) || r.Status == RequirementStatus.Overdue).ToList();

        var dtos = items.Select(r =>
        {
            var owner = r.Assignments.FirstOrDefault(a => a.IsPrimaryOwner)?.AssignedToUser.FullName
                        ?? r.Assignments.FirstOrDefault()?.AssignedToUser.FullName;
            var effectiveStatus = ComplianceAnalyticsService.IsRequirementOverdue(r, today)
                ? RequirementStatus.Overdue
                : r.Status;

            return new RequirementListItemDto(
                r.Id,
                r.RequirementCode,
                r.Title,
                r.Category,
                r.SourceDocumentId,
                r.SourceDocument?.Title,
                r.SourcePageNumber,
                r.ClauseReference,
                owner,
                r.DueDate,
                effectiveStatus,
                r.VerificationStatus,
                r.IsAiGenerated,
                r.ExtractionConfidence,
                r.IsAmbiguous,
                r.EvidenceItems.Count,
                r.EvidenceItems.Count(e => e.ReviewStatus == EvidenceReviewStatus.Approved),
                r.IsSeededDemo,
                r.UpdatedAt);
        }).ToList();

        return Ok(dtos);
    }

    [HttpPost]
    public async Task<ActionResult<RequirementDetailDto>> Create(
        Guid orgId,
        Guid projectId,
        [FromBody] CreateRequirementRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value))
            return Forbid();

        var projectExists = await _db.Projects.AnyAsync(p => p.Id == projectId, ct);
        if (!projectExists) return NotFound();

        if (request.SourceDocumentId.HasValue)
        {
            var docValid = await _db.Documents.AnyAsync(d => d.Id == request.SourceDocumentId.Value && d.ProjectId == projectId, ct);
            if (!docValid)
                return BadRequest(new { title = "Invalid Document", detail = "Source document does not belong to this project." });
        }

        var count = await _db.Requirements.IgnoreQueryFilters().CountAsync(r => r.ProjectId == projectId, ct);
        var req = new Requirement
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            RequirementCode = $"REQ-{count + 1:D4}",
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Category = request.Category,
            ResponsibleRoleLabel = request.ResponsibleRoleLabel?.Trim(),
            Frequency = request.Frequency?.Trim(),
            ExpectedEvidenceJson = JsonSerializer.Serialize(request.ExpectedEvidence ?? new List<string>()),
            SourceDocumentId = request.SourceDocumentId,
            SourceDocumentVersionId = request.SourceDocumentVersionId,
            SourcePageNumber = request.SourcePageNumber,
            ClauseReference = request.ClauseReference?.Trim(),
            OriginalSourceText = request.OriginalSourceText?.Trim(),
            IsAiGenerated = false,
            VerificationStatus = RequirementVerificationStatus.HumanApproved,
            VerifiedByUserId = _tenant.UserId.Value,
            VerifiedAt = DateTimeOffset.UtcNow,
            Status = RequirementStatus.NotStarted,
            DueDate = request.DueDate,
            ReminderDaysBefore = request.ReminderDaysBefore,
            IsRepeated = request.IsRepeated
        };

        _db.Requirements.Add(req);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "RequirementCreated", nameof(Requirement), req.Id.ToString(),
            new { req.RequirementCode, req.Title, req.Category }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return CreatedAtAction(nameof(GetById), new { orgId, projectId, requirementId = req.Id }, await BuildDetailAsync(req.Id, ct));
    }

    [HttpGet("{requirementId:guid}")]
    public async Task<ActionResult<RequirementDetailDto>> GetById(Guid orgId, Guid projectId, Guid requirementId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var detail = await BuildDetailAsync(requirementId, ct);
        if (detail == null || detail.ProjectId != projectId) return NotFound();
        return Ok(detail);
    }

    [HttpPut("{requirementId:guid}")]
    public async Task<ActionResult<RequirementDetailDto>> Update(
        Guid orgId,
        Guid projectId,
        Guid requirementId,
        [FromBody] UpdateRequirementRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value))
            return Forbid();

        var req = await _db.Requirements
            .Include(r => r.EvidenceItems)
            .FirstOrDefaultAsync(r => r.Id == requirementId && r.ProjectId == projectId, ct);
        if (req == null) return NotFound();

        if (request.Status == RequirementStatus.Approved)
        {
            if (!_access.CanReviewRequirementsAndEvidence(role.Value))
                return Forbid();
            if (req.VerificationStatus != RequirementVerificationStatus.HumanApproved)
                return BadRequest(new { title = "Review Required", detail = "AI-extracted requirement must pass human verification before it can be marked Approved." });
        }

        req.Title = request.Title.Trim();
        req.Description = request.Description.Trim();
        req.Category = request.Category;
        req.ResponsibleRoleLabel = request.ResponsibleRoleLabel?.Trim();
        req.Frequency = request.Frequency?.Trim();
        if (request.ExpectedEvidence != null)
            req.ExpectedEvidenceJson = JsonSerializer.Serialize(request.ExpectedEvidence);
        req.Status = request.Status;
        req.DueDate = request.DueDate;
        req.ReminderDaysBefore = request.ReminderDaysBefore;
        req.IsRepeated = request.IsRepeated;
        req.ClauseReference = request.ClauseReference?.Trim();

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "RequirementUpdated", nameof(Requirement), req.Id.ToString(),
            new { req.Status, req.DueDate }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(await BuildDetailAsync(req.Id, ct));
    }

    [HttpPost("{requirementId:guid}/review")]
    public async Task<ActionResult<RequirementDetailDto>> ReviewExtractedRequirement(
        Guid orgId,
        Guid projectId,
        Guid requirementId,
        [FromBody] ReviewExtractedRequirementRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanReviewRequirementsAndEvidence(role.Value))
            return Forbid();

        var req = await _db.Requirements.FirstOrDefaultAsync(r => r.Id == requirementId && r.ProjectId == projectId, ct);
        if (req == null) return NotFound();

        req.VerificationStatus = request.Decision;
        req.VerifiedByUserId = _tenant.UserId.Value;
        req.VerifiedAt = DateTimeOffset.UtcNow;
        req.VerificationNotes = request.Notes?.Trim();
        if (request.DueDateOverride.HasValue)
            req.DueDate = request.DueDateOverride;

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "RequirementHumanReviewed", nameof(Requirement), req.Id.ToString(),
            new { request.Decision, request.Notes }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(await BuildDetailAsync(req.Id, ct));
    }

    [HttpPost("{requirementId:guid}/assign")]
    public async Task<IActionResult> Assign(
        Guid orgId,
        Guid projectId,
        Guid requirementId,
        [FromBody] AssignRequirementRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanManageProject(role.Value))
            return Forbid();

        var req = await _db.Requirements.FirstOrDefaultAsync(r => r.Id == requirementId && r.ProjectId == projectId, ct);
        if (req == null) return NotFound();

        var targetInOrg = await _db.OrganizationMembers.AnyAsync(m => m.OrganizationId == orgId && m.UserId == request.AssignedToUserId && m.IsActive, ct);
        if (!targetInOrg)
            return BadRequest(new { title = "Invalid Assignee", detail = "User is not an active member of this organization." });

        if (request.IsPrimaryOwner)
        {
            var others = await _db.RequirementAssignments.Where(a => a.RequirementId == requirementId && a.IsPrimaryOwner).ToListAsync(ct);
            foreach (var o in others) o.IsPrimaryOwner = false;
        }

        var existing = await _db.RequirementAssignments.FirstOrDefaultAsync(a => a.RequirementId == requirementId && a.AssignedToUserId == request.AssignedToUserId, ct);
        if (existing != null)
        {
            existing.IsPrimaryOwner = request.IsPrimaryOwner;
        }
        else
        {
            _db.RequirementAssignments.Add(new RequirementAssignment
            {
                OrganizationId = orgId,
                ProjectId = projectId,
                RequirementId = requirementId,
                AssignedToUserId = request.AssignedToUserId,
                AssignedByUserId = _tenant.UserId.Value,
                IsPrimaryOwner = request.IsPrimaryOwner
            });
        }

        _db.Notifications.Add(new Notification
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            UserId = request.AssignedToUserId,
            Type = NotificationType.RequirementAssigned,
            Title = $"Assigned requirement {req.RequirementCode}",
            Message = $"You were assigned '{req.Title}'.",
            RelatedEntityType = nameof(Requirement),
            RelatedEntityId = req.Id
        });

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "RequirementAssigned", nameof(Requirement), req.Id.ToString(),
            new { request.AssignedToUserId, request.IsPrimaryOwner }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        return Ok(await BuildDetailAsync(req.Id, ct));
    }

    [HttpPost("{requirementId:guid}/comments")]
    public async Task<ActionResult<RequirementCommentDto>> AddComment(
        Guid orgId,
        Guid projectId,
        Guid requirementId,
        [FromBody] AddRequirementCommentRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || role == OrganizationRole.Viewer)
            return Forbid();

        if (string.IsNullOrWhiteSpace(request.Body))
            return BadRequest(new { title = "Invalid Comment", detail = "Comment body cannot be empty." });

        var reqExists = await _db.Requirements.AnyAsync(r => r.Id == requirementId && r.ProjectId == projectId, ct);
        if (!reqExists) return NotFound();

        var comment = new RequirementComment
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            RequirementId = requirementId,
            AuthorUserId = _tenant.UserId.Value,
            Body = request.Body.Trim()
        };
        _db.RequirementComments.Add(comment);
        await _db.SaveChangesAsync(ct);

        var authorName = await _db.Users.Where(u => u.Id == _tenant.UserId.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "User";
        return Ok(new RequirementCommentDto(comment.Id, comment.AuthorUserId, authorName, comment.Body, comment.CreatedAt));
    }

    private async Task<RequirementDetailDto?> BuildDetailAsync(Guid requirementId, CancellationToken ct)
    {
        var r = await _db.Requirements
            .AsNoTracking()
            .Include(x => x.SourceDocument)
            .Include(x => x.Assignments).ThenInclude(a => a.AssignedToUser)
            .Include(x => x.Comments).ThenInclude(c => c.AuthorUser)
            .FirstOrDefaultAsync(x => x.Id == requirementId, ct);

        if (r == null) return null;

        var expected = new List<string>();
        if (!string.IsNullOrWhiteSpace(r.ExpectedEvidenceJson))
        {
            try { expected = JsonSerializer.Deserialize<List<string>>(r.ExpectedEvidenceJson) ?? new List<string>(); }
            catch { /* ignore malformed historical JSON */ }
        }

        return new RequirementDetailDto(
            r.Id, r.ProjectId, r.RequirementCode, r.Title, r.Description, r.Category,
            r.ResponsibleRoleLabel, r.Frequency, expected,
            r.SourceDocumentId, r.SourceDocument?.Title, r.SourceDocumentVersionId,
            r.SourcePageNumber, r.ClauseReference, r.OriginalSourceText,
            r.IsAiGenerated, r.ExtractionConfidence, r.IsAmbiguous, r.AiInterpretationNote,
            r.AiModelName, r.PromptVersionTag,
            r.VerificationStatus, r.VerifiedByUserId, r.VerifiedAt, r.VerificationNotes,
            r.Status, r.DueDate, r.ReminderDaysBefore, r.IsRepeated,
            r.Assignments.Select(a => new RequirementAssignmentDto(a.Id, a.AssignedToUserId, a.AssignedToUser.FullName, a.AssignedToUser.Email, a.IsPrimaryOwner)).ToList(),
            r.Comments.OrderBy(c => c.CreatedAt).Select(c => new RequirementCommentDto(c.Id, c.AuthorUserId, c.AuthorUser.FullName, c.Body, c.CreatedAt)).ToList(),
            r.CreatedAt, r.UpdatedAt);
    }
}
