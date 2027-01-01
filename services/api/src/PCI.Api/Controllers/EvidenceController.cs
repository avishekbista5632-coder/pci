using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Evidence;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}/projects/{projectId:guid}/evidence")]
public class EvidenceController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IAuditService _audit;

    public EvidenceController(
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
    public async Task<ActionResult<IReadOnlyList<EvidenceDto>>> List(
        Guid orgId,
        Guid projectId,
        [FromQuery] Guid? requirementId,
        [FromQuery] EvidenceReviewStatus? reviewStatus,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var query = _db.Evidence
            .AsNoTracking()
            .Where(e => e.ProjectId == projectId)
            .Include(e => e.Requirement)
            .Include(e => e.Document)
            .Include(e => e.DocumentVersion)
            .Include(e => e.SubmittedByUser)
            .Include(e => e.Reviews).ThenInclude(r => r.ReviewerUser)
            .AsQueryable();

        if (requirementId.HasValue)
            query = query.Where(e => e.RequirementId == requirementId.Value);
        if (reviewStatus.HasValue)
            query = query.Where(e => e.ReviewStatus == reviewStatus.Value);

        var items = await query.OrderByDescending(e => e.SubmittedAt).ToListAsync(ct);
        return Ok(items.Select(MapEvidence).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<EvidenceDto>> Submit(
        Guid orgId,
        Guid projectId,
        [FromBody] SubmitEvidenceRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanSubmitEvidence(role.Value))
            return Forbid();

        var req = await _db.Requirements.FirstOrDefaultAsync(r => r.Id == request.RequirementId && r.ProjectId == projectId, ct);
        if (req == null)
            return NotFound(new { title = "Requirement Not Found", detail = "Target requirement not found in this project." });

        var doc = await _db.Documents
            .Include(d => d.Versions)
            .FirstOrDefaultAsync(d => d.Id == request.DocumentId && d.ProjectId == projectId, ct);
        if (doc == null)
            return NotFound(new { title = "Document Not Found", detail = "Evidence document not found in this project." });

        var versionId = request.DocumentVersionId ?? doc.CurrentVersionId;
        var version = doc.Versions.FirstOrDefault(v => v.Id == versionId);
        if (version == null)
            return BadRequest(new { title = "Invalid Document Version", detail = "Specified document version does not exist." });

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        // Uploaded evidence ALWAYS enters PendingReview — never auto-approved.
        var evidence = new Evidence
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            RequirementId = req.Id,
            DocumentId = doc.Id,
            DocumentVersionId = version.Id,
            EvidenceType = request.EvidenceType,
            Title = request.Title.Trim(),
            Notes = request.Notes?.Trim(),
            SubmittedByUserId = _tenant.UserId.Value,
            SubmittedAt = DateTimeOffset.UtcNow,
            ValidUntilDate = request.ValidUntilDate,
            ReviewStatus = EvidenceReviewStatus.PendingReview
        };
        _db.Evidence.Add(evidence);

        if (req.Status is RequirementStatus.NotStarted or RequirementStatus.InProgress or RequirementStatus.Rejected)
            req.Status = RequirementStatus.Submitted;

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "EvidenceSubmitted", nameof(Evidence), evidence.Id.ToString(),
            new { req.RequirementCode, evidence.EvidenceType, evidence.Title }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        var loaded = await _db.Evidence
            .AsNoTracking()
            .Include(e => e.Requirement)
            .Include(e => e.Document)
            .Include(e => e.DocumentVersion)
            .Include(e => e.SubmittedByUser)
            .Include(e => e.Reviews).ThenInclude(r => r.ReviewerUser)
            .FirstAsync(e => e.Id == evidence.Id, ct);

        return CreatedAtAction(nameof(List), new { orgId, projectId, requirementId = req.Id }, MapEvidence(loaded));
    }

    [HttpPost("{evidenceId:guid}/review")]
    public async Task<ActionResult<EvidenceDto>> Review(
        Guid orgId,
        Guid projectId,
        Guid evidenceId,
        [FromBody] ReviewEvidenceRequest request,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanReviewRequirementsAndEvidence(role.Value))
            return Forbid();

        if (request.Decision == EvidenceReviewStatus.PendingReview)
            return BadRequest(new { title = "Invalid Decision", detail = "Decision must be Approved, Rejected, or RevisionRequested." });

        var evidence = await _db.Evidence
            .Include(e => e.Requirement)
            .FirstOrDefaultAsync(e => e.Id == evidenceId && e.ProjectId == projectId, ct);
        if (evidence == null) return NotFound();

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var now = DateTimeOffset.UtcNow;
        evidence.ReviewStatus = request.Decision;
        evidence.LatestReviewerUserId = _tenant.UserId.Value;
        evidence.LatestReviewedAt = now;
        evidence.LatestReviewComments = request.Comments?.Trim();

        _db.EvidenceReviews.Add(new EvidenceReview
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            EvidenceId = evidence.Id,
            ReviewerUserId = _tenant.UserId.Value,
            Decision = request.Decision,
            Comments = request.Comments?.Trim(),
            ReviewedAt = now
        });

        // Update requirement status cleanly based on human decision
        if (request.Decision == EvidenceReviewStatus.Approved &&
            evidence.Requirement.VerificationStatus == RequirementVerificationStatus.HumanApproved)
        {
            evidence.Requirement.Status = RequirementStatus.Approved;
        }
        else if (request.Decision is EvidenceReviewStatus.Rejected or EvidenceReviewStatus.RevisionRequested)
        {
            var hasOtherApproved = await _db.Evidence.AnyAsync(e =>
                e.RequirementId == evidence.RequirementId &&
                e.Id != evidence.Id &&
                e.ReviewStatus == EvidenceReviewStatus.Approved, ct);
            if (!hasOtherApproved)
                evidence.Requirement.Status = RequirementStatus.Rejected;
        }

        _db.Notifications.Add(new Notification
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            UserId = evidence.SubmittedByUserId,
            Type = NotificationType.EvidenceReviewed,
            Title = $"Evidence {request.Decision}: {evidence.Title}",
            Message = request.Comments ?? $"Your evidence submission was marked {request.Decision}.",
            RelatedEntityType = nameof(Evidence),
            RelatedEntityId = evidence.Id
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "EvidenceReviewed", nameof(Evidence), evidence.Id.ToString(),
            new { request.Decision, request.Comments }, HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        var loaded = await _db.Evidence
            .AsNoTracking()
            .Include(e => e.Requirement)
            .Include(e => e.Document)
            .Include(e => e.DocumentVersion)
            .Include(e => e.SubmittedByUser)
            .Include(e => e.Reviews).ThenInclude(r => r.ReviewerUser)
            .FirstAsync(e => e.Id == evidence.Id, ct);

        return Ok(MapEvidence(loaded));
    }

    private static EvidenceDto MapEvidence(Evidence e) => new(
        e.Id,
        e.ProjectId,
        e.RequirementId,
        e.Requirement.RequirementCode,
        e.Requirement.Title,
        e.DocumentId,
        e.Document.Title,
        e.DocumentVersionId,
        e.DocumentVersion.VersionNumber,
        e.EvidenceType,
        e.Title,
        e.Notes,
        e.SubmittedByUserId,
        e.SubmittedByUser.FullName,
        e.SubmittedAt,
        e.ValidUntilDate,
        e.ReviewStatus,
        e.LatestReviewerUserId,
        e.LatestReviewedAt,
        e.LatestReviewComments,
        e.Reviews.OrderByDescending(r => r.ReviewedAt)
            .Select(r => new EvidenceReviewDto(r.Id, r.ReviewerUserId, r.ReviewerUser.FullName, r.Decision, r.Comments, r.ReviewedAt))
            .ToList());
}
