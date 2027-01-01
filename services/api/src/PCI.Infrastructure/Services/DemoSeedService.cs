using Microsoft.EntityFrameworkCore;
using PCI.Domain.Entities;
using PCI.Domain.Enums;
using PCI.Infrastructure.Persistence;

namespace PCI.Infrastructure.Services;

public static class DemoSeedService
{
    public static async Task SeedOrgDemoAsync(PciDbContext db, Guid orgId, Guid actorUserId, CancellationToken ct = default)
    {
        if (await db.Projects.IgnoreQueryFilters().AnyAsync(p => p.OrganizationId == orgId && p.IsSeededDemo, ct))
            return;

        if (!await db.PromptVersions.AnyAsync(ct))
        {
            db.PromptVersions.Add(new PromptVersion
            {
                Purpose = "RequirementExtraction",
                VersionTag = "v1.0.0",
                SystemPrompt = string.Empty, // Empty = use authoritative DEFAULT_SYSTEM_PROMPT in document-intelligence service
                OutputSchemaVersion = "1.0",
                IsActive = true
            });
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var roadProject = new Project
        {
            OrganizationId = orgId,
            Name = "[DEMO] Mugling–Pokhara Highway Lot-2 Rehabilitation",
            Code = "DEMO-MPH-L2",
            ClientOrEmployer = "Department of Roads (DoR), Project Directorate (ADB)",
            Contractor = "Himalayan Infrastructure JV",
            Consultant = "SMEC / ITECO Nepal JV",
            Location = "Tanahun–Kaski, Gandaki Province, Nepal",
            ProjectType = ProjectType.Road,
            ContractNumber = "DOR-ADB-2081-MPH-02",
            ContractValue = 2850000000m,
            Currency = "NPR",
            StartDate = today.AddDays(-120),
            CompletionDate = today.AddDays(365),
            Status = ProjectStatus.Active,
            IsSeededDemo = true
        };
        db.Projects.Add(roadProject);

        db.ProjectMembers.Add(new ProjectMember
        {
            OrganizationId = orgId,
            ProjectId = roadProject.Id,
            UserId = actorUserId,
            Role = OrganizationRole.OrganizationAdmin
        });

        var demoDoc = new Document
        {
            OrganizationId = orgId,
            ProjectId = roadProject.Id,
            Title = "[DEMO] Particular Conditions & Technical Specifications (Road Works)",
            Category = DocumentCategory.ContractAgreement,
            CurrentVersionNumber = 1,
            IsSeededDemo = true
        };
        var demoVer = new DocumentVersion
        {
            OrganizationId = orgId,
            ProjectId = roadProject.Id,
            DocumentId = demoDoc.Id,
            VersionNumber = 1,
            OriginalFileName = "DEMO-MPH-Contract-Extract.pdf",
            MimeType = "application/pdf",
            FileType = DocumentFileType.Pdf,
            FileSizeBytes = 1024,
            FileHashSha256 = "000000000000000000000000000000000000000000000000000000000000demo",
            StorageKey = $"{orgId}/{roadProject.Id}/demo.pdf",
            PageCount = 2,
            ProcessingStatus = ProcessingStatus.Completed,
            UploadedByUserId = actorUserId
        };
        demoDoc.CurrentVersionId = demoVer.Id;
        db.Documents.Add(demoDoc);
        db.DocumentVersions.Add(demoVer);

        db.DocumentExtractions.AddRange(
            new DocumentExtraction
            {
                OrganizationId = orgId,
                ProjectId = roadProject.Id,
                DocumentVersionId = demoVer.Id,
                PageNumber = 1,
                ExtractionMethod = "NativePdf",
                ExtractedText = "Clause 4.9 Quality Assurance: The Contractor shall establish and submit a Project Quality Assurance Plan (QAP) to the Engineer within 28 days of Commencement Date."
            },
            new DocumentExtraction
            {
                OrganizationId = orgId,
                ProjectId = roadProject.Id,
                DocumentVersionId = demoVer.Id,
                PageNumber = 2,
                ExtractionMethod = "NativePdf",
                ExtractedText = "Clause 14.3 Material Testing & EMP: Bitumen penetration and Marshall Stability laboratory test certificates shall be approved prior to asphalt laying. Monthly Environmental Monitoring Reports must be submitted."
            });

        var req1 = new Requirement
        {
            OrganizationId = orgId,
            ProjectId = roadProject.Id,
            RequirementCode = "REQ-0001",
            Title = "Submit Project Quality Assurance Plan (QAP)",
            Description = "Establish and submit the Project Quality Assurance Plan to the Supervision Consultant prior to permanent works.",
            Category = RequirementCategory.QualityAssurance,
            ResponsibleRoleLabel = "Quality Engineer",
            Frequency = "Once",
            SourceDocumentId = demoDoc.Id,
            SourceDocumentVersionId = demoVer.Id,
            SourcePageNumber = 1,
            ClauseReference = "Clause 4.9",
            OriginalSourceText = "The Contractor shall establish and submit a Project Quality Assurance Plan (QAP) to the Engineer within 28 days of Commencement Date.",
            IsAiGenerated = true,
            ExtractionConfidence = 0.96,
            AiModelName = "demo-seed",
            PromptVersionTag = "v1.0.0",
            VerificationStatus = RequirementVerificationStatus.HumanApproved,
            VerifiedByUserId = actorUserId,
            VerifiedAt = DateTimeOffset.UtcNow,
            Status = RequirementStatus.Approved,
            DueDate = today.AddDays(-30),
            IsSeededDemo = true
        };

        var req2 = new Requirement
        {
            OrganizationId = orgId,
            ProjectId = roadProject.Id,
            RequirementCode = "REQ-0002",
            Title = "Bitumen & Marshall Stability Lab Test Certificates",
            Description = "Submit certified material lab test reports for bitumen batch and asphalt mix design before surfacing.",
            Category = RequirementCategory.MaterialTesting,
            ResponsibleRoleLabel = "Quality Engineer",
            Frequency = "Per-Lot",
            SourceDocumentId = demoDoc.Id,
            SourceDocumentVersionId = demoVer.Id,
            SourcePageNumber = 2,
            ClauseReference = "Clause 14.3",
            OriginalSourceText = "Bitumen penetration and Marshall Stability laboratory test certificates shall be approved prior to asphalt laying.",
            IsAiGenerated = true,
            ExtractionConfidence = 0.93,
            AiModelName = "demo-seed",
            PromptVersionTag = "v1.0.0",
            VerificationStatus = RequirementVerificationStatus.HumanApproved,
            VerifiedByUserId = actorUserId,
            VerifiedAt = DateTimeOffset.UtcNow,
            Status = RequirementStatus.Submitted,
            DueDate = today.AddDays(5),
            IsSeededDemo = true
        };

        var req3 = new Requirement
        {
            OrganizationId = orgId,
            ProjectId = roadProject.Id,
            RequirementCode = "REQ-0003",
            Title = "Monthly Environmental & Slope Protection Monitoring Report",
            Description = "Submit monthly EMP compliance checklist covering spoil disposal, dust suppression, and river siltation barriers.",
            Category = RequirementCategory.EnvironmentalCompliance,
            ResponsibleRoleLabel = "Site Engineer",
            Frequency = "Monthly",
            SourceDocumentId = demoDoc.Id,
            SourceDocumentVersionId = demoVer.Id,
            SourcePageNumber = 2,
            ClauseReference = "Clause 14.3",
            OriginalSourceText = "Monthly Environmental Monitoring Reports must be submitted.",
            IsAiGenerated = true,
            ExtractionConfidence = 0.91,
            AiModelName = "demo-seed",
            PromptVersionTag = "v1.0.0",
            VerificationStatus = RequirementVerificationStatus.PendingHumanReview,
            Status = RequirementStatus.NotStarted,
            DueDate = today.AddDays(-2),
            IsRepeated = true,
            IsSeededDemo = true
        };

        db.Requirements.AddRange(req1, req2, req3);
        await db.SaveChangesAsync(ct);
    }
}
