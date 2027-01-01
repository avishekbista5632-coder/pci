using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using PCI.Application.DTOs.Analytics;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PCI.Infrastructure.Services;

public interface IReportGeneratorService
{
    Task<(byte[] Bytes, string ContentType, string FileName)> GenerateAsync(
        Guid orgId,
        Guid projectId,
        ReportType reportType,
        ReportFormat format,
        CancellationToken ct = default);
}

public class ReportGeneratorService : IReportGeneratorService
{
    private readonly PciDbContext _db;
    private readonly IComplianceAnalyticsService _analytics;

    static ReportGeneratorService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReportGeneratorService(PciDbContext db, IComplianceAnalyticsService analytics)
    {
        _db = db;
        _analytics = analytics;
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> GenerateAsync(
        Guid orgId,
        Guid projectId,
        ReportType reportType,
        ReportFormat format,
        CancellationToken ct = default)
    {
        var project = await _db.Projects
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrganizationId == orgId && p.Id == projectId, ct)
            ?? throw new KeyNotFoundException("Project not found.");

        var generatedAt = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(generatedAt.UtcDateTime);
        var scopeLabel = GetScopeLabel(reportType);
        var (headers, rows) = await BuildReportTableAsync(orgId, projectId, reportType, today, ct);

        var slug = reportType.ToString().ToLowerInvariant();
        if (format == ReportFormat.Excel)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Report");
            ws.Cell(1, 1).Value = $"Project Compliance Intelligence (PCI) — {scopeLabel}";
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(2, 1).Value = $"Project: {project.Name} ({project.Code}) | Contract: {project.ContractNumber} | Location: {project.Location}";
            ws.Cell(3, 1).Value = $"Generated At (UTC): {generatedAt:yyyy-MM-dd HH:mm:ss} | Scope: {scopeLabel}";

            int headerRow = 5;
            for (int c = 0; c < headers.Count; c++)
            {
                var cell = ws.Cell(headerRow, c + 1);
                cell.Value = headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F172A");
                cell.Style.Font.FontColor = XLColor.White;
            }

            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < headers.Count; c++)
                {
                    ws.Cell(headerRow + 1 + r, c + 1).Value = rows[r][c];
                }
            }

            ws.Columns().AdjustToContents();
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return (
                ms.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"{project.Code}-{slug}-{generatedAt:yyyyMMdd}.xlsx");
        }
        else
        {
            var pdfBytes = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(24);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Text($"Project Compliance Intelligence (PCI) — {scopeLabel}").Bold().FontSize(14).FontColor("#0F172A");
                        col.Item().Text($"Project: {project.Name} ({project.Code}) | Client: {project.ClientOrEmployer} | Contractor: {project.Contractor}");
                        col.Item().Text($"Contract: {project.ContractNumber} | Generated (UTC): {generatedAt:yyyy-MM-dd HH:mm:ss} | Scope: {scopeLabel}")
                            .FontSize(8).FontColor("#475569");
                        col.Item().PaddingVertical(4).LineHorizontal(1).LineColor("#CBD5E1");
                    });

                    page.Content().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            for (int i = 0; i < headers.Count; i++)
                                cols.RelativeColumn();
                        });

                        table.Header(h =>
                        {
                            foreach (var hdr in headers)
                            {
                                h.Cell().Background("#0F172A").Padding(5)
                                    .Text(hdr).Bold().FontColor("#FFFFFF").FontSize(8);
                            }
                        });

                        if (rows.Count == 0)
                        {
                            table.Cell().ColumnSpan((uint)headers.Count).Padding(8)
                                .Text("No records matched this report scope.").Italic().FontColor("#64748B");
                        }
                        else
                        {
                            foreach (var row in rows)
                            {
                                foreach (var cell in row)
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4)
                                        .Text(cell);
                                }
                            }
                        }
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("PCI Compliance Assistant (Human-Verified Register) — Page ");
                        x.CurrentPageNumber();
                        x.Span(" of ");
                        x.TotalPages();
                    });
                });
            }).GeneratePdf();

            return (pdfBytes, "application/pdf", $"{project.Code}-{slug}-{generatedAt:yyyyMMdd}.pdf");
        }
    }

    private async Task<(List<string> Headers, List<List<string>> Rows)> BuildReportTableAsync(
        Guid orgId,
        Guid projectId,
        ReportType reportType,
        DateOnly today,
        CancellationToken ct)
    {
        switch (reportType)
        {
            case ReportType.ProjectComplianceSummary:
            {
                var summary = await _analytics.GetProjectAnalyticsAsync(orgId, projectId, today, ct);
                var headers = new List<string> { "Category", "Total Applicable", "Approved", "Pending / In Progress", "Overdue", "Completion %" };
                var rows = summary.CategoryBreakdown
                    .Select(c => new List<string>
                    {
                        c.Category.ToString(),
                        c.TotalApplicable.ToString(),
                        c.Approved.ToString(),
                        c.PendingOrInProgress.ToString(),
                        c.Overdue.ToString(),
                        $"{c.CompletionPercentage:F2}%"
                    })
                    .ToList();
                rows.Add(new List<string>
                {
                    "TOTAL (Human-Approved Register)",
                    summary.TotalApplicableRequirements.ToString(),
                    summary.ApprovedRequirements.ToString(),
                    (summary.TotalApplicableRequirements - summary.ApprovedRequirements).ToString(),
                    summary.OverdueRequirements.ToString(),
                    $"{summary.ComplianceCompletionPercentage:F2}%"
                });
                return (headers, rows);
            }

            case ReportType.OutstandingRequirements:
            case ReportType.OverdueRequirements:
            {
                var reqs = await _db.Requirements
                    .AsNoTracking()
                    .Where(r => r.OrganizationId == orgId
                                && r.ProjectId == projectId
                                && r.VerificationStatus == RequirementVerificationStatus.HumanApproved
                                && r.Status != RequirementStatus.Approved
                                && r.Status != RequirementStatus.NotApplicable)
                    .Include(r => r.SourceDocument)
                    .Include(r => r.Assignments).ThenInclude(a => a.AssignedToUser)
                    .OrderBy(r => r.DueDate)
                    .ToListAsync(ct);

                if (reportType == ReportType.OverdueRequirements)
                    reqs = reqs.Where(r => ComplianceAnalyticsService.IsRequirementOverdue(r, today) || r.Status == RequirementStatus.Overdue).ToList();

                var headers = new List<string> { "Code", "Title", "Category", "Due Date", "Status", "Owner", "Clause" };
                var rows = reqs.Select(r => new List<string>
                {
                    r.RequirementCode,
                    r.Title,
                    r.Category.ToString(),
                    r.DueDate?.ToString("yyyy-MM-dd") ?? "Unspecified",
                    r.Status.ToString(),
                    r.Assignments.FirstOrDefault()?.AssignedToUser.FullName ?? "Unassigned",
                    r.ClauseReference ?? "-"
                }).ToList();
                return (headers, rows);
            }

            case ReportType.EvidenceSubmissionReport:
            {
                var evs = await _db.Evidence
                    .AsNoTracking()
                    .Where(e => e.OrganizationId == orgId && e.ProjectId == projectId)
                    .Include(e => e.Requirement)
                    .Include(e => e.Document)
                    .Include(e => e.SubmittedByUser)
                    .OrderByDescending(e => e.SubmittedAt)
                    .ToListAsync(ct);

                var headers = new List<string> { "Requirement", "Evidence Title", "Type", "Document", "Submitted By", "Submitted At", "Review Status" };
                var rows = evs.Select(e => new List<string>
                {
                    $"{e.Requirement.RequirementCode}: {e.Requirement.Title}",
                    e.Title,
                    e.EvidenceType.ToString(),
                    e.Document.Title,
                    e.SubmittedByUser.FullName,
                    e.SubmittedAt.ToString("yyyy-MM-dd"),
                    e.ReviewStatus.ToString()
                }).ToList();
                return (headers, rows);
            }

            case ReportType.QualityDocumentationReport:
            {
                var docs = await _db.Documents
                    .AsNoTracking()
                    .Where(d => d.OrganizationId == orgId && d.ProjectId == projectId)
                    .Include(d => d.Versions)
                    .OrderBy(d => d.Category).ThenBy(d => d.Title)
                    .ToListAsync(ct);

                var headers = new List<string> { "Title", "Category", "Latest Version", "File Type", "Processing Status", "SHA-256 (Prefix)" };
                var rows = docs.Select(d =>
                {
                    var latest = d.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
                    return new List<string>
                    {
                        d.Title,
                        d.Category.ToString(),
                        $"v{d.CurrentVersionNumber}",
                        latest?.FileType.ToString() ?? "-",
                        latest?.ProcessingStatus.ToString() ?? "-",
                        latest?.FileHashSha256[..Math.Min(12, latest.FileHashSha256.Length)] ?? "-"
                    };
                }).ToList();
                return (headers, rows);
            }

            case ReportType.RequirementSourceTraceability:
            {
                var reqs = await _db.Requirements
                    .AsNoTracking()
                    .Where(r => r.OrganizationId == orgId && r.ProjectId == projectId)
                    .Include(r => r.SourceDocument)
                    .OrderBy(r => r.RequirementCode)
                    .ToListAsync(ct);

                var headers = new List<string> { "Code", "Title", "Source Document", "Page", "Clause", "Verification", "AI Model / Prompt", "Source Excerpt" };
                var rows = reqs.Select(r => new List<string>
                {
                    r.RequirementCode,
                    r.Title,
                    r.SourceDocument?.Title ?? "Manual Entry",
                    r.SourcePageNumber?.ToString() ?? "-",
                    r.ClauseReference ?? "-",
                    r.VerificationStatus.ToString(),
                    r.IsAiGenerated ? $"{r.AiModelName ?? "-"} ({r.PromptVersionTag ?? "-"})" : "Manual",
                    Truncate(r.OriginalSourceText ?? "-", 120)
                }).ToList();
                return (headers, rows);
            }

            case ReportType.AuditHistory:
            {
                var logs = await _db.AuditLogs
                    .AsNoTracking()
                    .Where(a => a.OrganizationId == orgId && a.ProjectId == projectId)
                    .OrderByDescending(a => a.CreatedAt)
                    .Take(500)
                    .ToListAsync(ct);

                var headers = new List<string> { "Timestamp (UTC)", "Actor", "Action", "Entity Type", "Entity ID", "Details" };
                var rows = logs.Select(a => new List<string>
                {
                    a.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                    a.ActorEmail,
                    a.Action,
                    a.EntityType,
                    a.EntityId,
                    Truncate(a.DetailsJson ?? "-", 100)
                }).ToList();
                return (headers, rows);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(reportType));
        }
    }

    private static string GetScopeLabel(ReportType type) => type switch
    {
        ReportType.ProjectComplianceSummary => "Project Compliance Summary",
        ReportType.OutstandingRequirements => "Outstanding Requirements",
        ReportType.OverdueRequirements => "Overdue Requirements",
        ReportType.EvidenceSubmissionReport => "Evidence Submission Report",
        ReportType.QualityDocumentationReport => "Quality Documentation Report",
        ReportType.RequirementSourceTraceability => "Requirement Source Traceability Report",
        ReportType.AuditHistory => "Audit History Report",
        _ => type.ToString()
    };

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "...";
}
