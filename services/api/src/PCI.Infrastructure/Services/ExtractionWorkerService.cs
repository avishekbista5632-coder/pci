using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PCI.Application.Interfaces;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;

namespace PCI.Infrastructure.Services;

public class ExtractionWorkerOptions
{
    public const string SectionName = "ExtractionWorker";
    public int RecoverySweepIntervalSeconds { get; set; } = 30;
    public int StaleRunningMinutes { get; set; } = 15;
}

public interface IExtractionJobQueue
{
    ValueTask EnqueueAsync(Guid jobId, CancellationToken ct = default);
    bool TryEnqueue(Guid jobId);
    void MarkReleased(Guid jobId);
    IAsyncEnumerable<Guid> DequeueAllAsync(CancellationToken ct);
}

public class ChannelExtractionJobQueue : IExtractionJobQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(500)
    {
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly ConcurrentDictionary<Guid, byte> _trackedJobIds = new();

    public async ValueTask EnqueueAsync(Guid jobId, CancellationToken ct = default)
    {
        if (!_trackedJobIds.TryAdd(jobId, 0))
            return;

        try
        {
            await _channel.Writer.WriteAsync(jobId, ct);
        }
        catch
        {
            _trackedJobIds.TryRemove(jobId, out _);
            throw;
        }
    }

    public bool TryEnqueue(Guid jobId)
    {
        if (!_trackedJobIds.TryAdd(jobId, 0))
            return false;

        if (_channel.Writer.TryWrite(jobId))
            return true;

        _trackedJobIds.TryRemove(jobId, out _);
        return false;
    }

    public void MarkReleased(Guid jobId) => _trackedJobIds.TryRemove(jobId, out _);

    public IAsyncEnumerable<Guid> DequeueAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}

public interface IExtractionJobRecoveryService
{
    Task<int> RecoverPendingJobsAsync(TimeSpan? staleRunningThreshold = null, CancellationToken ct = default);
}

public class ExtractionJobRecoveryService : IExtractionJobRecoveryService
{
    private readonly PciDbContext _db;
    private readonly IExtractionJobQueue _queue;
    private readonly ExtractionWorkerOptions _options;
    private readonly ILogger<ExtractionJobRecoveryService> _logger;

    public ExtractionJobRecoveryService(
        PciDbContext db,
        IExtractionJobQueue queue,
        IOptions<ExtractionWorkerOptions> options,
        ILogger<ExtractionJobRecoveryService> logger)
    {
        _db = db;
        _queue = queue;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<int> RecoverPendingJobsAsync(TimeSpan? staleRunningThreshold = null, CancellationToken ct = default)
    {
        var threshold = staleRunningThreshold ?? TimeSpan.FromMinutes(Math.Max(1, _options.StaleRunningMinutes));
        var cutoff = DateTimeOffset.UtcNow - threshold;

        // Reconcile stale Running jobs left behind by an abrupt crash or restart
        var staleJobs = await _db.ExtractionJobs
            .IgnoreQueryFilters()
            .Include(j => j.DocumentVersion)
            .Where(j => j.Status == ExtractionJobStatus.Running && j.StartedAt != null && j.StartedAt < cutoff)
            .ToListAsync(ct);

        foreach (var stale in staleJobs)
        {
            if (stale.AttemptCount < stale.MaxAttempts)
            {
                stale.Status = ExtractionJobStatus.Retrying;
                stale.ErrorMessage = "Recovered after API restart or stalled worker timeout.";
                _queue.MarkReleased(stale.Id);
            }
            else
            {
                stale.Status = ExtractionJobStatus.Failed;
                stale.ErrorMessage = "Job exceeded maximum retry attempts after stalled execution.";
                stale.DocumentVersion.ProcessingStatus = ProcessingStatus.Failed;
                stale.DocumentVersion.ProcessingError = stale.ErrorMessage;
                _db.Notifications.Add(new Notification
                {
                    OrganizationId = stale.OrganizationId,
                    ProjectId = stale.ProjectId,
                    UserId = stale.DocumentVersion.UploadedByUserId,
                    Type = NotificationType.ExtractionFailed,
                    Title = "Document processing failed",
                    Message = $"Extraction stalled and failed for '{stale.DocumentVersion.OriginalFileName}'.",
                    RelatedEntityType = nameof(DocumentVersion),
                    RelatedEntityId = stale.DocumentVersionId
                });
            }
        }

        if (staleJobs.Count > 0)
            await _db.SaveChangesAsync(ct);

        // Re-enqueue Queued or Retrying jobs
        var pendingJobIds = await _db.ExtractionJobs
            .IgnoreQueryFilters()
            .Where(j => j.Status == ExtractionJobStatus.Queued || j.Status == ExtractionJobStatus.Retrying)
            .OrderBy(j => j.CreatedAt)
            .Select(j => j.Id)
            .ToListAsync(ct);

        var enqueuedCount = 0;
        foreach (var id in pendingJobIds)
        {
            if (_queue.TryEnqueue(id))
                enqueuedCount++;
        }

        if (enqueuedCount > 0 || staleJobs.Count > 0)
        {
            _logger.LogInformation(
                "Extraction recovery sweep complete: {StaleCount} stale job(s) reconciled, {EnqueuedCount} pending job(s) re-enqueued.",
                staleJobs.Count, enqueuedCount);
        }

        return enqueuedCount;
    }
}

public interface IExtractionProcessor
{
    Task ProcessJobAsync(Guid jobId, CancellationToken ct = default);
}

public class ExtractionProcessor : IExtractionProcessor
{
    private readonly PciDbContext _db;
    private readonly IObjectStorageService _storage;
    private readonly IDocumentIntelligenceClient _docClient;
    private readonly IAuditService _audit;
    private readonly ILogger<ExtractionProcessor> _logger;

    public ExtractionProcessor(
        PciDbContext db,
        IObjectStorageService storage,
        IDocumentIntelligenceClient docClient,
        IAuditService audit,
        ILogger<ExtractionProcessor> logger)
    {
        _db = db;
        _storage = storage;
        _docClient = docClient;
        _audit = audit;
        _logger = logger;
    }

    public async Task ProcessJobAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.ExtractionJobs
            .IgnoreQueryFilters()
            .Include(j => j.DocumentVersion)
            .ThenInclude(v => v.Document)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);

        if (job == null || job.Status == ExtractionJobStatus.Succeeded)
            return;

        job.Status = ExtractionJobStatus.Running;
        job.AttemptCount++;
        job.StartedAt = DateTimeOffset.UtcNow;
        job.ErrorMessage = null;
        await _db.SaveChangesAsync(ct);

        try
        {
            if (job.JobType == ExtractionJobType.TextAndOcrExtraction)
                await RunTextExtractionAsync(job, ct);
            else
                await RunAiExtractionAsync(job, ct);

            job.Status = ExtractionJobStatus.Succeeded;
            job.CompletedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ExtractionJob {JobId} failed on attempt {Attempt}", job.Id, job.AttemptCount);
            job.ErrorMessage = ex.Message;
            job.Status = job.AttemptCount < job.MaxAttempts
                ? ExtractionJobStatus.Retrying
                : ExtractionJobStatus.Failed;

            if (job.Status == ExtractionJobStatus.Failed)
            {
                job.DocumentVersion.ProcessingStatus = ProcessingStatus.Failed;
                job.DocumentVersion.ProcessingError = ex.Message;
                _db.Notifications.Add(new Notification
                {
                    OrganizationId = job.OrganizationId,
                    ProjectId = job.ProjectId,
                    UserId = job.DocumentVersion.UploadedByUserId,
                    Type = NotificationType.ExtractionFailed,
                    Title = "Document processing failed",
                    Message = $"Extraction failed for '{job.DocumentVersion.OriginalFileName}': {ex.Message}",
                    RelatedEntityType = nameof(DocumentVersion),
                    RelatedEntityId = job.DocumentVersionId
                });
            }

            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task RunTextExtractionAsync(ExtractionJob job, CancellationToken ct)
    {
        var version = job.DocumentVersion;
        version.ProcessingStatus = ProcessingStatus.ExtractingText;
        await _db.SaveChangesAsync(ct);

        await using var stream = await _storage.OpenReadAsync(version.StorageKey, ct);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        var b64 = Convert.ToBase64String(ms.ToArray());

        var result = await _docClient.ExtractTextAsync(
            new PyTextExtractRequest(version.Id.ToString(), version.OriginalFileName, version.FileHashSha256, b64),
            ct);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        // Replace existing page extractions for idempotency on retry
        var oldPages = await _db.DocumentExtractions
            .IgnoreQueryFilters()
            .Where(e => e.DocumentVersionId == version.Id)
            .ToListAsync(ct);
        if (oldPages.Count > 0)
            _db.DocumentExtractions.RemoveRange(oldPages);

        foreach (var page in result.Pages)
        {
            _db.DocumentExtractions.Add(new DocumentExtraction
            {
                OrganizationId = job.OrganizationId,
                ProjectId = job.ProjectId,
                DocumentVersionId = version.Id,
                PageNumber = page.PageNumber,
                ExtractionMethod = page.ExtractionMethod,
                OcrConfidence = page.OcrConfidence,
                ExtractedText = page.Text,
                LayoutMetadataJson = page.LayoutMetadata.HasValue ? page.LayoutMetadata.Value.GetRawText() : null
            });
        }

        if (Enum.TryParse<DocumentFileType>(result.DetectedFileType, true, out var detectedType))
            version.FileType = detectedType;

        version.PageCount = result.PageCount;
        version.ProcessingStatus = ProcessingStatus.Extracted;
        version.ProcessingError = result.Warnings.Count > 0 ? string.Join("; ", result.Warnings) : null;

        _db.Notifications.Add(new Notification
        {
            OrganizationId = job.OrganizationId,
            ProjectId = job.ProjectId,
            UserId = version.UploadedByUserId,
            Type = NotificationType.ExtractionCompleted,
            Title = "Document text extracted",
            Message = $"Extracted {result.PageCount} page(s) from '{version.OriginalFileName}' ({result.OcrPagesCount} via OCR).",
            RelatedEntityType = nameof(DocumentVersion),
            RelatedEntityId = version.Id
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _audit.LogAsync(job.OrganizationId, job.ProjectId, null, "system",
            "DocumentTextExtracted", nameof(DocumentVersion), version.Id.ToString(),
            new { result.PageCount, result.OcrPagesCount, result.DetectedFileType }, cancellationToken: ct);
    }

    private async Task RunAiExtractionAsync(ExtractionJob job, CancellationToken ct)
    {
        var version = job.DocumentVersion;
        version.ProcessingStatus = ProcessingStatus.AiExtracting;
        await _db.SaveChangesAsync(ct);

        var pages = await _db.DocumentExtractions
            .IgnoreQueryFilters()
            .Where(e => e.DocumentVersionId == version.Id)
            .OrderBy(e => e.PageNumber)
            .Select(e => new PyPageTextInput(e.PageNumber, e.ExtractedText))
            .ToListAsync(ct);

        if (pages.Count == 0)
            throw new InvalidOperationException("No extracted document pages found. Run text extraction first.");

        var modelConfig = await _db.AIModelConfigurations
            .AsNoTracking()
            .Where(m => m.IsActive && (m.OrganizationId == null || m.OrganizationId == job.OrganizationId))
            .OrderByDescending(m => m.OrganizationId.HasValue)
            .FirstOrDefaultAsync(ct);

        var promptVersion = await _db.PromptVersions
            .AsNoTracking()
            .Where(p => p.IsActive && p.Purpose == "RequirementExtraction")
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

        job.AIModelConfigurationId = modelConfig?.Id;
        job.PromptVersionId = promptVersion?.Id;

        var aiResp = await _docClient.ExtractRequirementsAsync(
            new PyAiExtractRequest(
                version.DocumentId.ToString(),
                version.Id.ToString(),
                version.Document.Title,
                version.Document.Category.ToString(),
                pages,
                promptVersion?.VersionTag ?? "v1.0.0",
                string.IsNullOrWhiteSpace(promptVersion?.SystemPrompt) ? null : promptVersion.SystemPrompt,
                modelConfig?.BaseUrl,
                null, // LLM API key lives inside Python service environment configuration
                modelConfig?.ModelName),
            ct);

        job.InputTokens = aiResp.InputTokens;
        job.OutputTokens = aiResp.OutputTokens;
        if (modelConfig != null)
        {
            job.EstimatedCostUsd =
                (aiResp.InputTokens / 1_000_000m) * modelConfig.InputCostPer1MTokensUsd +
                (aiResp.OutputTokens / 1_000_000m) * modelConfig.OutputCostPer1MTokensUsd;
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var existingCount = await _db.Requirements
            .IgnoreQueryFilters()
            .CountAsync(r => r.ProjectId == job.ProjectId, ct);

        foreach (var cand in aiResp.Requirements)
        {
            existingCount++;
            DateOnly? parsedDeadline = DateOnly.TryParse(cand.Deadline, out var d) ? d : null;
            var category = MapCategory(cand.Category);

            _db.Requirements.Add(new Requirement
            {
                OrganizationId = job.OrganizationId,
                ProjectId = job.ProjectId,
                RequirementCode = $"REQ-{existingCount:D4}",
                Title = cand.RequirementTitle.Trim(),
                Description = cand.Description.Trim(),
                Category = category,
                ResponsibleRoleLabel = cand.ResponsibleRole,
                Frequency = cand.Frequency,
                ExpectedEvidenceJson = JsonSerializer.Serialize(cand.EvidenceRequired),
                SourceDocumentId = version.DocumentId,
                SourceDocumentVersionId = version.Id,
                SourcePageNumber = cand.PageNumber,
                ClauseReference = cand.ClauseReference,
                OriginalSourceText = cand.OriginalSourceText,
                IsAiGenerated = true,
                ExtractionConfidence = cand.Confidence,
                IsAmbiguous = cand.IsAmbiguous,
                AiInterpretationNote = cand.AiInterpretationNote,
                AiModelName = aiResp.ModelUsed,
                PromptVersionTag = aiResp.PromptVersion,
                VerificationStatus = RequirementVerificationStatus.PendingHumanReview,
                Status = RequirementStatus.NotStarted,
                DueDate = parsedDeadline
            });
        }

        if (aiResp.Requirements.Count > 0)
        {
            version.ProcessingStatus = ProcessingStatus.PendingReview;
            version.ProcessingError = aiResp.Warnings.Count > 0
                ? string.Join("; ", aiResp.Warnings)
                : null;
            _db.Notifications.Add(new Notification
            {
                OrganizationId = job.OrganizationId,
                ProjectId = job.ProjectId,
                UserId = version.UploadedByUserId,
                Type = NotificationType.ExtractionCompleted,
                Title = "Requirements ready for human review",
                Message = $"AI extracted {aiResp.Requirements.Count} requirement(s) from '{version.OriginalFileName}' using {aiResp.ModelUsed}. Review them in Extracted Requirements Review.",
                RelatedEntityType = nameof(DocumentVersion),
                RelatedEntityId = version.Id
            });
        }
        else
        {
            version.ProcessingStatus = ProcessingStatus.Extracted;
            version.ProcessingError = aiResp.Warnings.Count > 0
                ? $"AI extraction completed with 0 requirements ({aiResp.RejectedCandidatesCount} rejected): {string.Join("; ", aiResp.Warnings)}"
                : "AI extraction completed: no compliance requirements were found in this document.";
            _db.Notifications.Add(new Notification
            {
                OrganizationId = job.OrganizationId,
                ProjectId = job.ProjectId,
                UserId = version.UploadedByUserId,
                Type = NotificationType.ExtractionCompleted,
                Title = "No compliance requirements found",
                Message = $"AI finished analyzing '{version.OriginalFileName}' ({aiResp.ModelUsed}) but found 0 compliance requirements to review.",
                RelatedEntityType = nameof(DocumentVersion),
                RelatedEntityId = version.Id
            });
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _audit.LogAsync(job.OrganizationId, job.ProjectId, null, "system",
            "AiRequirementsExtracted", nameof(DocumentVersion), version.Id.ToString(),
            new { ExtractedCount = aiResp.Requirements.Count, aiResp.RejectedCandidatesCount, aiResp.ModelUsed, aiResp.PromptVersion }, cancellationToken: ct);
    }

    private static RequirementCategory MapCategory(string category) => category switch
    {
        "Quality Assurance" => RequirementCategory.QualityAssurance,
        "Quality Control" => RequirementCategory.QualityControl,
        "Material Testing" => RequirementCategory.MaterialTesting,
        "Environmental Compliance" => RequirementCategory.EnvironmentalCompliance,
        "Health and Safety" => RequirementCategory.HealthAndSafety,
        "Documentation" => RequirementCategory.Documentation,
        "Progress Reporting" => RequirementCategory.ProgressReporting,
        "Financial and Contractual" => RequirementCategory.FinancialAndContractual,
        "Inspection and Approval" => RequirementCategory.InspectionAndApproval,
        "Completion and Handover" => RequirementCategory.CompletionAndHandover,
        _ => RequirementCategory.Documentation
    };
}

public class ExtractionWorkerService : BackgroundService
{
    private readonly IExtractionJobQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ExtractionWorkerOptions _options;
    private readonly ILogger<ExtractionWorkerService> _logger;

    public ExtractionWorkerService(
        IExtractionJobQueue queue,
        IServiceScopeFactory scopeFactory,
        IOptions<ExtractionWorkerOptions> options,
        ILogger<ExtractionWorkerService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunRecoverySweepAsync(stoppingToken);

        var sweepTask = RunPeriodicRecoveryLoopAsync(stoppingToken);
        try
        {
            await foreach (var jobId in _queue.DequeueAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<IExtractionProcessor>();
                    await processor.ProcessJobAsync(jobId, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Unhandled error processing ExtractionJob {JobId}", jobId);
                }
                finally
                {
                    _queue.MarkReleased(jobId);
                }
            }
        }
        finally
        {
            try { await sweepTask; } catch (OperationCanceledException) { }
        }
    }

    private async Task RunPeriodicRecoveryLoopAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, _options.RecoverySweepIntervalSeconds));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunRecoverySweepAsync(stoppingToken);
        }
    }

    private async Task RunRecoverySweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var recovery = scope.ServiceProvider.GetRequiredService<IExtractionJobRecoveryService>();
            await recovery.RecoverPendingJobsAsync(ct: stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Extraction job recovery sweep encountered an error.");
        }
    }
}
