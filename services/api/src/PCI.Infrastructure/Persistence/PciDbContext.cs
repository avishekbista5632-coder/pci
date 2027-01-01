using Microsoft.EntityFrameworkCore;
using PCI.Application.Interfaces;
using PCI.Domain.Common;
using PCI.Domain.Entities;

namespace PCI.Infrastructure.Persistence;

public class PciDbContext : DbContext
{
    private readonly ITenantContext? _tenantContext;

    public PciDbContext(DbContextOptions<PciDbContext> options, ITenantContext? tenantContext = null)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<DocumentExtraction> DocumentExtractions => Set<DocumentExtraction>();
    public DbSet<ExtractionJob> ExtractionJobs => Set<ExtractionJob>();
    public DbSet<AIModelConfiguration> AIModelConfigurations => Set<AIModelConfiguration>();
    public DbSet<PromptVersion> PromptVersions => Set<PromptVersion>();
    public DbSet<Requirement> Requirements => Set<Requirement>();
    public DbSet<RequirementAssignment> RequirementAssignments => Set<RequirementAssignment>();
    public DbSet<RequirementComment> RequirementComments => Set<RequirementComment>();
    public DbSet<Evidence> Evidence => Set<Evidence>();
    public DbSet<EvidenceReview> EvidenceReviews => Set<EvidenceReview>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Organizations
        modelBuilder.Entity<Organization>(e =>
        {
            e.ToTable("organizations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            e.Property(x => x.RegistrationNumber).HasMaxLength(100);
            e.Property(x => x.Country).HasMaxLength(80).IsRequired();
            e.Property(x => x.PreferredLocale).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        // Users
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.NormalizedEmail).HasMaxLength(256).IsRequired();
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.PasswordHash).IsRequired();
            e.HasIndex(x => x.NormalizedEmail).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        // OrganizationMembers
        modelBuilder.Entity<OrganizationMember>(e =>
        {
            e.ToTable("organization_members");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.OrganizationId, x.UserId }).IsUnique();
            e.HasOne(x => x.Organization).WithMany(o => o.Members).HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany(u => u.OrganizationMemberships).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.Organization.IsDeleted && !x.User.IsDeleted);
        });

        // RefreshTokens
        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.TokenFamilyId);
            e.HasOne(x => x.User).WithMany(u => u.RefreshTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => !x.User.IsDeleted);
        });

        // PasswordResetTokens
        modelBuilder.Entity<PasswordResetToken>(e =>
        {
            e.ToTable("password_reset_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => !x.User.IsDeleted);
        });

        // Projects
        modelBuilder.Entity<Project>(e =>
        {
            e.ToTable("projects");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(250).IsRequired();
            e.Property(x => x.Code).HasMaxLength(64).IsRequired();
            e.Property(x => x.ClientOrEmployer).HasMaxLength(250).IsRequired();
            e.Property(x => x.Contractor).HasMaxLength(250).IsRequired();
            e.Property(x => x.Consultant).HasMaxLength(250);
            e.Property(x => x.Location).HasMaxLength(250).IsRequired();
            e.Property(x => x.ContractNumber).HasMaxLength(120).IsRequired();
            e.Property(x => x.ContractValue).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(10).IsRequired();
            e.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
            e.HasOne(x => x.Organization).WithMany(o => o.Projects).HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (_tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value));
        });

        // ProjectMembers
        modelBuilder.Entity<ProjectMember>(e =>
        {
            e.ToTable("project_members");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.OrganizationId, x.ProjectId, x.UserId }).IsUnique();
            e.HasOne(x => x.Project).WithMany(p => p.Members).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany(u => u.ProjectMemberships).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });

        // Documents
        modelBuilder.Entity<Document>(e =>
        {
            e.ToTable("documents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.HasIndex(x => new { x.OrganizationId, x.ProjectId });
            e.HasOne(x => x.Project).WithMany(p => p.Documents).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (_tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value));
        });

        // DocumentVersions
        modelBuilder.Entity<DocumentVersion>(e =>
        {
            e.ToTable("document_versions");
            e.HasKey(x => x.Id);
            e.Property(x => x.OriginalFileName).HasMaxLength(300).IsRequired();
            e.Property(x => x.MimeType).HasMaxLength(150).IsRequired();
            e.Property(x => x.FileHashSha256).HasMaxLength(64).IsRequired();
            e.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
            e.HasIndex(x => new { x.DocumentId, x.VersionNumber }).IsUnique();
            e.HasIndex(x => new { x.OrganizationId, x.ProjectId, x.FileHashSha256 });
            e.HasOne(x => x.Document).WithMany(d => d.Versions).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.UploadedByUser).WithMany().HasForeignKey(x => x.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (_tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value));
        });

        // DocumentExtractions
        modelBuilder.Entity<DocumentExtraction>(e =>
        {
            e.ToTable("document_extractions");
            e.HasKey(x => x.Id);
            e.Property(x => x.ExtractionMethod).HasMaxLength(40).IsRequired();
            e.HasIndex(x => new { x.DocumentVersionId, x.PageNumber }).IsUnique();
            e.HasOne(x => x.DocumentVersion).WithMany(v => v.Extractions).HasForeignKey(x => x.DocumentVersionId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });

        // ExtractionJobs
        modelBuilder.Entity<ExtractionJob>(e =>
        {
            e.ToTable("extraction_jobs");
            e.HasKey(x => x.Id);
            e.Property(x => x.IdempotencyKey).HasMaxLength(150).IsRequired();
            e.Property(x => x.EstimatedCostUsd).HasPrecision(12, 6);
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => new { x.OrganizationId, x.DocumentVersionId, x.JobType });
            e.HasOne(x => x.DocumentVersion).WithMany(v => v.ExtractionJobs).HasForeignKey(x => x.DocumentVersionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.AIModelConfiguration).WithMany().HasForeignKey(x => x.AIModelConfigurationId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.PromptVersion).WithMany().HasForeignKey(x => x.PromptVersionId).OnDelete(DeleteBehavior.SetNull);
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });

        // AIModelConfigurations & PromptVersions
        modelBuilder.Entity<AIModelConfiguration>(e =>
        {
            e.ToTable("ai_model_configurations");
            e.HasKey(x => x.Id);
            e.Property(x => x.ProviderName).HasMaxLength(100).IsRequired();
            e.Property(x => x.BaseUrl).HasMaxLength(300).IsRequired();
            e.Property(x => x.ModelName).HasMaxLength(150).IsRequired();
            e.Property(x => x.InputCostPer1MTokensUsd).HasPrecision(12, 4);
            e.Property(x => x.OutputCostPer1MTokensUsd).HasPrecision(12, 4);
        });

        modelBuilder.Entity<PromptVersion>(e =>
        {
            e.ToTable("prompt_versions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Purpose).HasMaxLength(80).IsRequired();
            e.Property(x => x.VersionTag).HasMaxLength(40).IsRequired();
            e.HasIndex(x => new { x.Purpose, x.VersionTag }).IsUnique();
        });

        // Requirements
        modelBuilder.Entity<Requirement>(e =>
        {
            e.ToTable("requirements");
            e.HasKey(x => x.Id);
            e.Property(x => x.RequirementCode).HasMaxLength(64).IsRequired();
            e.Property(x => x.Title).HasMaxLength(350).IsRequired();
            e.Property(x => x.ClauseReference).HasMaxLength(120);
            e.Property(x => x.ResponsibleRoleLabel).HasMaxLength(120);
            e.Property(x => x.Frequency).HasMaxLength(60);
            e.Property(x => x.AiModelName).HasMaxLength(120);
            e.Property(x => x.PromptVersionTag).HasMaxLength(40);
            e.HasIndex(x => new { x.OrganizationId, x.ProjectId, x.Status });
            e.HasIndex(x => new { x.ProjectId, x.RequirementCode }).IsUnique();
            e.HasOne(x => x.Project).WithMany(p => p.Requirements).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.SourceDocument).WithMany().HasForeignKey(x => x.SourceDocumentId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.SourceDocumentVersion).WithMany().HasForeignKey(x => x.SourceDocumentVersionId).OnDelete(DeleteBehavior.SetNull);
            e.HasQueryFilter(x => !x.IsDeleted && (_tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value));
        });

        // RequirementAssignments
        modelBuilder.Entity<RequirementAssignment>(e =>
        {
            e.ToTable("requirement_assignments");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.RequirementId, x.AssignedToUserId }).IsUnique();
            e.HasOne(x => x.Requirement).WithMany(r => r.Assignments).HasForeignKey(x => x.RequirementId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.AssignedToUser).WithMany().HasForeignKey(x => x.AssignedToUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });

        // RequirementComments
        modelBuilder.Entity<RequirementComment>(e =>
        {
            e.ToTable("requirement_comments");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Requirement).WithMany(r => r.Comments).HasForeignKey(x => x.RequirementId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.AuthorUser).WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (_tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value));
        });

        // Evidence
        modelBuilder.Entity<Evidence>(e =>
        {
            e.ToTable("evidence");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.HasIndex(x => new { x.OrganizationId, x.ProjectId, x.RequirementId });
            e.HasOne(x => x.Requirement).WithMany(r => r.EvidenceItems).HasForeignKey(x => x.RequirementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DocumentVersion).WithMany().HasForeignKey(x => x.DocumentVersionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.SubmittedByUser).WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (_tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value));
        });

        // EvidenceReviews
        modelBuilder.Entity<EvidenceReview>(e =>
        {
            e.ToTable("evidence_reviews");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Evidence).WithMany(ev => ev.Reviews).HasForeignKey(x => x.EvidenceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ReviewerUser).WithMany().HasForeignKey(x => x.ReviewerUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });

        // Notifications
        modelBuilder.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.OrganizationId, x.UserId, x.IsRead });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });

        // AuditLogs
        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.ActorEmail).HasMaxLength(256).IsRequired();
            e.Property(x => x.Action).HasMaxLength(120).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(120).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.OrganizationId, x.CreatedAt });
            e.HasIndex(x => new { x.OrganizationId, x.ProjectId, x.CreatedAt });
            e.HasQueryFilter(x => _tenantContext == null || !_tenantContext.OrganizationId.HasValue || x.OrganizationId == _tenantContext.OrganizationId.Value);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
        return base.SaveChangesAsync(cancellationToken);
    }
}
