using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PCI.Application.DTOs.Documents;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Services;
using PCI.Infrastructure.Storage;

namespace PCI.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orgs/{orgId:guid}/projects/{projectId:guid}/documents")]
public class DocumentsController : ControllerBase
{
    private readonly PciDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccessControlService _access;
    private readonly IObjectStorageService _storage;
    private readonly IMalwareScanner _malwareScanner;
    private readonly IExtractionJobQueue _jobQueue;
    private readonly IAuditService _audit;
    private readonly StorageOptions _storageOpts;

    public DocumentsController(
        PciDbContext db,
        ITenantContext tenant,
        IAccessControlService access,
        IObjectStorageService storage,
        IMalwareScanner malwareScanner,
        IExtractionJobQueue jobQueue,
        IAuditService audit,
        IOptions<StorageOptions> storageOpts)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
        _storage = storage;
        _malwareScanner = malwareScanner;
        _jobQueue = jobQueue;
        _audit = audit;
        _storageOpts = storageOpts.Value;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DocumentDto>>> List(
        Guid orgId,
        Guid projectId,
        [FromQuery] DocumentCategory? category,
        [FromQuery] ProcessingStatus? status,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var query = _db.Documents
            .AsNoTracking()
            .Where(d => d.ProjectId == projectId)
            .Include(d => d.Versions)
            .AsQueryable();

        if (category.HasValue)
            query = query.Where(d => d.Category == category.Value);
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(d => d.Title.ToLower().Contains(search.Trim().ToLower()));

        var docs = await query.OrderByDescending(d => d.UpdatedAt).ToListAsync(ct);

        var result = docs.Select(d =>
        {
            var latest = d.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
            return new DocumentDto(
                d.Id, d.OrganizationId, d.ProjectId, d.Title, d.Category,
                d.CurrentVersionNumber, d.CurrentVersionId,
                latest?.FileType, latest?.ProcessingStatus, latest?.OriginalFileName,
                latest?.FileSizeBytes, latest?.FileHashSha256, latest?.PageCount,
                d.IsSeededDemo, d.CreatedAt, d.UpdatedAt);
        });

        if (status.HasValue)
            result = result.Where(r => r.LatestProcessingStatus == status.Value);

        return Ok(result.ToList());
    }

    [HttpPost]
    [RequestSizeLimit(55_000_000)]
    public async Task<ActionResult<DocumentUploadResponse>> Upload(
        Guid orgId,
        Guid projectId,
        [FromForm] IFormFile file,
        [FromForm] string? title,
        [FromForm] DocumentCategory category = DocumentCategory.ContractAgreement,
        [FromForm] bool rejectDuplicates = false,
        CancellationToken ct = default)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value))
            return Forbid();

        var projectExists = await _db.Projects.AnyAsync(p => p.Id == projectId, ct);
        if (!projectExists) return NotFound();

        if (file == null || file.Length == 0)
            return BadRequest(new { title = "Invalid File", detail = "A non-empty file is required." });

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        FileIntegrityValidator.ValidatedFileInfo validated;
        try
        {
            validated = await FileIntegrityValidator.ValidateAsync(ms, file.FileName, _storageOpts.MaxUploadSizeBytes, ct);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { title = "File Validation Failed", detail = ex.Message });
        }

        var scanResult = await _malwareScanner.ScanAsync(ms, file.FileName, ct);
        if (!scanResult.IsClean)
            return BadRequest(new { title = "Security Scan Failed", detail = $"File rejected by malware scanner ({scanResult.ThreatName})." });

        // Duplicate file hash detection within the project
        var duplicateVersion = await _db.DocumentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.ProjectId == projectId && v.FileHashSha256 == validated.Sha256Hex, ct);

        if (rejectDuplicates && duplicateVersion != null)
        {
            return Conflict(new
            {
                title = "Duplicate Document",
                detail = "An identical file (matching SHA-256 hash) already exists in this project.",
                duplicateOfDocumentId = duplicateVersion.DocumentId
            });
        }

        var docId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var storageKey = $"{orgId}/{projectId}/{docId}/{versionId}/{Guid.NewGuid():N}{validated.SafeExtension}";
        await _storage.UploadAsync(storageKey, ms, validated.MimeType, ct);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var docTitle = string.IsNullOrWhiteSpace(title)
            ? Path.GetFileNameWithoutExtension(file.FileName)
            : title.Trim();

        var doc = new Document
        {
            Id = docId,
            OrganizationId = orgId,
            ProjectId = projectId,
            Title = docTitle,
            Category = category,
            CurrentVersionNumber = 1,
            CurrentVersionId = versionId
        };
        _db.Documents.Add(doc);

        var version = new DocumentVersion
        {
            Id = versionId,
            OrganizationId = orgId,
            ProjectId = projectId,
            DocumentId = docId,
            VersionNumber = 1,
            OriginalFileName = Path.GetFileName(file.FileName),
            MimeType = validated.MimeType,
            FileType = validated.FileType,
            FileSizeBytes = validated.Sha256Hex.Length > 0 ? ms.Length : file.Length,
            FileHashSha256 = validated.Sha256Hex,
            StorageKey = storageKey,
            ProcessingStatus = ProcessingStatus.Queued,
            UploadedByUserId = _tenant.UserId.Value
        };
        _db.DocumentVersions.Add(version);

        var job = new ExtractionJob
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            DocumentVersionId = versionId,
            JobType = ExtractionJobType.TextAndOcrExtraction,
            Status = ExtractionJobStatus.Queued,
            IdempotencyKey = $"{versionId}:TextAndOcrExtraction"
        };
        _db.ExtractionJobs.Add(job);

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _jobQueue.EnqueueAsync(job.Id, ct);

        await _audit.LogAsync(orgId, projectId, _tenant.UserId, _tenant.UserEmail ?? "user",
            "DocumentUploaded", nameof(Document), docId.ToString(),
            new { doc.Title, doc.Category, version.OriginalFileName, version.FileHashSha256 },
            HttpContext.Connection.RemoteIpAddress?.ToString(), HttpContext.TraceIdentifier, ct);

        var uploaderName = await _db.Users.Where(u => u.Id == _tenant.UserId.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "User";

        return CreatedAtAction(nameof(GetById), new { orgId, projectId, documentId = docId },
            new DocumentUploadResponse(
                new DocumentDto(doc.Id, orgId, projectId, doc.Title, doc.Category, 1, versionId,
                    version.FileType, version.ProcessingStatus, version.OriginalFileName, version.FileSizeBytes,
                    version.FileHashSha256, null, false, doc.CreatedAt, doc.UpdatedAt),
                new DocumentVersionDto(version.Id, docId, 1, version.OriginalFileName, version.MimeType,
                    version.FileType, version.FileSizeBytes, version.FileHashSha256, null,
                    version.ProcessingStatus, null, version.UploadedByUserId, uploaderName, version.CreatedAt),
                job.Id,
                duplicateVersion != null,
                duplicateVersion?.DocumentId));
    }

    [HttpPost("{documentId:guid}/versions")]
    [RequestSizeLimit(55_000_000)]
    public async Task<ActionResult<DocumentUploadResponse>> UploadNewVersion(
        Guid orgId,
        Guid projectId,
        Guid documentId,
        [FromForm] IFormFile file,
        CancellationToken ct = default)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value))
            return Forbid();

        var doc = await _db.Documents.FirstOrDefaultAsync(d => d.Id == documentId && d.ProjectId == projectId, ct);
        if (doc == null) return NotFound();

        if (file == null || file.Length == 0)
            return BadRequest(new { title = "Invalid File", detail = "A non-empty file is required." });

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        FileIntegrityValidator.ValidatedFileInfo validated;
        try
        {
            validated = await FileIntegrityValidator.ValidateAsync(ms, file.FileName, _storageOpts.MaxUploadSizeBytes, ct);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { title = "File Validation Failed", detail = ex.Message });
        }

        var scan = await _malwareScanner.ScanAsync(ms, file.FileName, ct);
        if (!scan.IsClean)
            return BadRequest(new { title = "Security Scan Failed", detail = $"File rejected ({scan.ThreatName})." });

        var nextVersionNumber = doc.CurrentVersionNumber + 1;
        var versionId = Guid.NewGuid();
        var storageKey = $"{orgId}/{projectId}/{documentId}/{versionId}/{Guid.NewGuid():N}{validated.SafeExtension}";
        await _storage.UploadAsync(storageKey, ms, validated.MimeType, ct);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        doc.CurrentVersionNumber = nextVersionNumber;
        doc.CurrentVersionId = versionId;

        var version = new DocumentVersion
        {
            Id = versionId,
            OrganizationId = orgId,
            ProjectId = projectId,
            DocumentId = documentId,
            VersionNumber = nextVersionNumber,
            OriginalFileName = Path.GetFileName(file.FileName),
            MimeType = validated.MimeType,
            FileType = validated.FileType,
            FileSizeBytes = ms.Length,
            FileHashSha256 = validated.Sha256Hex,
            StorageKey = storageKey,
            ProcessingStatus = ProcessingStatus.Queued,
            UploadedByUserId = _tenant.UserId.Value
        };
        _db.DocumentVersions.Add(version);

        var job = new ExtractionJob
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            DocumentVersionId = versionId,
            JobType = ExtractionJobType.TextAndOcrExtraction,
            Status = ExtractionJobStatus.Queued,
            IdempotencyKey = $"{versionId}:TextAndOcrExtraction"
        };
        _db.ExtractionJobs.Add(job);

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await _jobQueue.EnqueueAsync(job.Id, ct);

        var uploaderName = await _db.Users.Where(u => u.Id == _tenant.UserId.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "User";

        return Ok(new DocumentUploadResponse(
            new DocumentDto(doc.Id, orgId, projectId, doc.Title, doc.Category, doc.CurrentVersionNumber, versionId,
                version.FileType, version.ProcessingStatus, version.OriginalFileName, version.FileSizeBytes,
                version.FileHashSha256, null, doc.IsSeededDemo, doc.CreatedAt, doc.UpdatedAt),
            new DocumentVersionDto(version.Id, documentId, nextVersionNumber, version.OriginalFileName, version.MimeType,
                version.FileType, version.FileSizeBytes, version.FileHashSha256, null,
                version.ProcessingStatus, null, version.UploadedByUserId, uploaderName, version.CreatedAt),
            job.Id,
            false,
            null));
    }

    [HttpGet("{documentId:guid}")]
    public async Task<ActionResult<DocumentDetailDto>> GetById(Guid orgId, Guid projectId, Guid documentId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var doc = await _db.Documents
            .AsNoTracking()
            .Where(d => d.Id == documentId && d.ProjectId == projectId)
            .Include(d => d.Versions).ThenInclude(v => v.UploadedByUser)
            .Include(d => d.Versions).ThenInclude(v => v.ExtractionJobs)
            .FirstOrDefaultAsync(ct);

        if (doc == null) return NotFound();

        var latest = doc.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
        var docDto = new DocumentDto(
            doc.Id, doc.OrganizationId, doc.ProjectId, doc.Title, doc.Category,
            doc.CurrentVersionNumber, doc.CurrentVersionId,
            latest?.FileType, latest?.ProcessingStatus, latest?.OriginalFileName,
            latest?.FileSizeBytes, latest?.FileHashSha256, latest?.PageCount,
            doc.IsSeededDemo, doc.CreatedAt, doc.UpdatedAt);

        var versions = doc.Versions
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new DocumentVersionDto(
                v.Id, v.DocumentId, v.VersionNumber, v.OriginalFileName, v.MimeType, v.FileType,
                v.FileSizeBytes, v.FileHashSha256, v.PageCount, v.ProcessingStatus, v.ProcessingError,
                v.UploadedByUserId, v.UploadedByUser.FullName, v.CreatedAt))
            .ToList();

        var jobs = doc.Versions
            .SelectMany(v => v.ExtractionJobs)
            .OrderByDescending(j => j.CreatedAt)
            .Select(j => new ExtractionJobDto(
                j.Id, j.DocumentVersionId, j.JobType, j.Status, j.AttemptCount,
                j.InputTokens, j.OutputTokens, j.EstimatedCostUsd, j.ErrorMessage,
                j.CreatedAt, j.CompletedAt))
            .ToList();

        return Ok(new DocumentDetailDto(docDto, versions, jobs));
    }

    [HttpGet("{documentId:guid}/versions/{versionId:guid}/extractions")]
    public async Task<ActionResult<IReadOnlyList<DocumentExtractionPageDto>>> GetExtractions(
        Guid orgId, Guid projectId, Guid documentId, Guid versionId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var pages = await _db.DocumentExtractions
            .AsNoTracking()
            .Where(e => e.ProjectId == projectId && e.DocumentVersionId == versionId && e.DocumentVersion.DocumentId == documentId)
            .OrderBy(e => e.PageNumber)
            .Select(e => new DocumentExtractionPageDto(e.Id, e.PageNumber, e.ExtractionMethod, e.OcrConfidence, e.ExtractedText, e.LayoutMetadataJson))
            .ToListAsync(ct);

        return Ok(pages);
    }

    [HttpGet("{documentId:guid}/versions/{versionId:guid}/download")]
    public Task<IActionResult> Download(Guid orgId, Guid projectId, Guid documentId, Guid versionId, CancellationToken ct) =>
        StreamDocumentAsync(orgId, projectId, documentId, versionId, inline: false, ct);

    [HttpGet("{documentId:guid}/versions/{versionId:guid}/preview")]
    public Task<IActionResult> Preview(Guid orgId, Guid projectId, Guid documentId, Guid versionId, CancellationToken ct) =>
        StreamDocumentAsync(orgId, projectId, documentId, versionId, inline: true, ct);

    private async Task<IActionResult> StreamDocumentAsync(Guid orgId, Guid projectId, Guid documentId, Guid versionId, bool inline, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null) return Forbid();

        var version = await _db.DocumentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == versionId && v.DocumentId == documentId && v.ProjectId == projectId, ct);
        if (version == null) return NotFound();

        var stream = await _storage.OpenReadAsync(version.StorageKey, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (inline)
        {
            Response.Headers["Content-Disposition"] = $"inline; filename=\"{version.OriginalFileName}\"";
            Response.Headers["Content-Security-Policy"] = "sandbox";
            return File(stream, version.MimeType);
        }

        return File(stream, version.MimeType, version.OriginalFileName);
    }

    [HttpPost("{documentId:guid}/versions/{versionId:guid}/reprocess")]
    public async Task<IActionResult> ReprocessTextExtraction(
        Guid orgId, Guid projectId, Guid documentId, Guid versionId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value))
            return Forbid();

        var version = await _db.DocumentVersions
            .FirstOrDefaultAsync(v => v.Id == versionId && v.DocumentId == documentId && v.ProjectId == projectId, ct);
        if (version == null) return NotFound();

        var activeJob = await _db.ExtractionJobs.FirstOrDefaultAsync(j =>
            j.DocumentVersionId == versionId &&
            j.JobType == ExtractionJobType.TextAndOcrExtraction &&
            (j.Status == ExtractionJobStatus.Queued || j.Status == ExtractionJobStatus.Running), ct);
        if (activeJob != null)
            return Conflict(new { title = "Job Already Running", detail = "An extraction job is already in progress for this version.", jobId = activeJob.Id });

        var job = new ExtractionJob
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            DocumentVersionId = versionId,
            JobType = ExtractionJobType.TextAndOcrExtraction,
            Status = ExtractionJobStatus.Queued,
            IdempotencyKey = $"{versionId}:TextAndOcrExtraction:{Guid.NewGuid():N}"
        };
        version.ProcessingStatus = ProcessingStatus.Queued;
        version.ProcessingError = null;
        _db.ExtractionJobs.Add(job);
        await _db.SaveChangesAsync(ct);

        await _jobQueue.EnqueueAsync(job.Id, ct);
        return Accepted(new { jobId = job.Id });
    }

    [HttpPost("{documentId:guid}/versions/{versionId:guid}/extract-requirements")]
    public async Task<IActionResult> TriggerAiRequirementExtraction(
        Guid orgId, Guid projectId, Guid documentId, Guid versionId, CancellationToken ct)
    {
        if (_tenant.UserId == null) return Unauthorized();
        var role = await _access.GetEffectiveProjectRoleAsync(orgId, projectId, _tenant.UserId.Value, ct);
        if (role == null || !_access.CanUploadDocuments(role.Value))
            return Forbid();

        var version = await _db.DocumentVersions
            .FirstOrDefaultAsync(v => v.Id == versionId && v.DocumentId == documentId && v.ProjectId == projectId, ct);
        if (version == null) return NotFound();

        var hasText = await _db.DocumentExtractions.AnyAsync(e => e.DocumentVersionId == versionId, ct);
        if (!hasText)
            return BadRequest(new { title = "Text Not Extracted", detail = "Wait for text/OCR extraction to complete before running AI requirement extraction." });

        var existingActive = await _db.ExtractionJobs.FirstOrDefaultAsync(j =>
            j.DocumentVersionId == versionId &&
            j.JobType == ExtractionJobType.AiRequirementExtraction &&
            (j.Status == ExtractionJobStatus.Queued || j.Status == ExtractionJobStatus.Running), ct);
        if (existingActive != null)
            return Conflict(new { title = "Job Already Running", detail = "AI extraction job already queued/running.", jobId = existingActive.Id });

        var job = new ExtractionJob
        {
            OrganizationId = orgId,
            ProjectId = projectId,
            DocumentVersionId = versionId,
            JobType = ExtractionJobType.AiRequirementExtraction,
            Status = ExtractionJobStatus.Queued,
            IdempotencyKey = $"{versionId}:AiRequirementExtraction:{Guid.NewGuid():N}"
        };
        _db.ExtractionJobs.Add(job);
        await _db.SaveChangesAsync(ct);

        await _jobQueue.EnqueueAsync(job.Id, ct);
        return Accepted(new { jobId = job.Id });
    }
}
