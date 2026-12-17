using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Domain.Entities;
using RiskOps.Infrastructure.Identity;

namespace RiskOps.Infrastructure.Persistence;

public sealed class RiskOpsDbContext
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>, IRiskOpsDbContext
{
    private readonly ICurrentUserService? _currentUser;

    // Empty when unauthenticated so tenant-scoped queries fail closed unless IgnoreQueryFilters() is explicit.
    private Guid CurrentOrgId => _currentUser?.IsAuthenticated == true ? _currentUser.OrganizationId : Guid.Empty;

    public RiskOpsDbContext(
        DbContextOptions<RiskOpsDbContext> options,
        ICurrentUserService? currentUser = null) : base(options)
    {
        _currentUser = currentUser;
    }

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Facility> Facilities => Set<Facility>();
    public DbSet<FacilityManager> FacilityManagers => Set<FacilityManager>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetMaintenanceRecord> AssetMaintenanceRecords => Set<AssetMaintenanceRecord>();
    public DbSet<Inspection> Inspections => Set<Inspection>();
    public DbSet<InspectionAsset> InspectionAssets => Set<InspectionAsset>();
    public DbSet<InspectionItem> InspectionItems => Set<InspectionItem>();
    public DbSet<RiskScoringConfig> RiskScoringConfigs => Set<RiskScoringConfig>();
    public DbSet<RiskFinding> RiskFindings => Set<RiskFinding>();
    public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();
    public DbSet<CorrectiveAction> CorrectiveActions => Set<CorrectiveAction>();
    public DbSet<ActionComment> ActionComments => Set<ActionComment>();
    public DbSet<ActionHistory> ActionHistories => Set<ActionHistory>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<InspectionTemplate> InspectionTemplates => Set<InspectionTemplate>();
    public DbSet<InspectionTemplateItem> InspectionTemplateItems => Set<InspectionTemplateItem>();
    public DbSet<EscalationPolicy> EscalationPolicies => Set<EscalationPolicy>();
    public DbSet<ImpairmentPermit> ImpairmentPermits => Set<ImpairmentPermit>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var isSqlServer = Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true;

        // ApplicationUser
        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.FullName).HasMaxLength(150).IsRequired();
            e.Property(u => u.JobTitle).HasMaxLength(120);
            e.HasIndex(u => new { u.OrganizationId, u.IsActive });
            e.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(u => u.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ApplicationRole>(e =>
        {
            e.Property(r => r.Description).HasMaxLength(300);
        });

        // Organization
        builder.Entity<Organization>(e =>
        {
            e.ToTable("Organizations");
            e.Property(o => o.Code).HasMaxLength(40).IsRequired();
            e.Property(o => o.Name).HasMaxLength(200).IsRequired();
            e.Property(o => o.Industry).HasMaxLength(120).IsRequired();
            e.Property(o => o.HeadquartersLocation).HasMaxLength(200).IsRequired();
            e.Property(o => o.ContactEmail).HasMaxLength(256);
            e.Property(o => o.Description).HasMaxLength(1000);
            e.HasIndex(o => o.Code).IsUnique();
        });

        // RefreshToken
        builder.Entity<RefreshToken>(e =>
        {
            e.ToTable("RefreshTokens");
            e.Property(t => t.TokenHash).HasMaxLength(128).IsRequired();
            e.Property(t => t.CreatedByIp).HasMaxLength(64);
            e.Property(t => t.RevokedByIp).HasMaxLength(64);
            e.Property(t => t.ReplacedByTokenHash).HasMaxLength(128);
            e.Property(t => t.RevocationReason).HasMaxLength(200);
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => new { t.UserId, t.ExpiresAt });
            e.HasIndex(t => new { t.ExpiresAt, t.RevokedAt });
            e.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Facility
        builder.Entity<Facility>(e =>
        {
            e.ToTable("Facilities");
            e.Property(f => f.Code).HasMaxLength(40).IsRequired();
            e.Property(f => f.Name).HasMaxLength(200).IsRequired();
            e.Property(f => f.AddressLine).HasMaxLength(300).IsRequired();
            e.Property(f => f.City).HasMaxLength(120).IsRequired();
            e.Property(f => f.StateProvince).HasMaxLength(120).IsRequired();
            e.Property(f => f.Country).HasMaxLength(100).IsRequired();
            e.Property(f => f.PostalCode).HasMaxLength(24).IsRequired();
            e.Property(f => f.FloorAreaSqMeters).HasPrecision(14, 2);
            e.Property(f => f.PrimaryOperations).HasMaxLength(500);
            e.Property(f => f.Notes).HasMaxLength(2000);
            ConfigureRowVersion(e.Property(f => f.RowVersion), isSqlServer);

            e.HasIndex(f => new { f.OrganizationId, f.Code }).IsUnique();
            e.HasIndex(f => new { f.OrganizationId, f.Status, f.Type });
            e.HasQueryFilter(f => f.OrganizationId == CurrentOrgId);

            e.HasOne(f => f.Organization)
                .WithMany(o => o.Facilities)
                .HasForeignKey(f => f.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // FacilityManager (join table)
        builder.Entity<FacilityManager>(e =>
        {
            e.ToTable("FacilityManagers");
            e.HasKey(fm => new { fm.FacilityId, fm.UserId });
            e.HasIndex(fm => new { fm.OrganizationId, fm.UserId });
            e.HasQueryFilter(fm => fm.OrganizationId == CurrentOrgId);

            e.HasOne(fm => fm.Facility)
                .WithMany(f => f.FacilityManagers)
                .HasForeignKey(fm => fm.FacilityId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(fm => fm.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Asset
        builder.Entity<Asset>(e =>
        {
            e.ToTable("Assets");
            e.Property(a => a.AssetTag).HasMaxLength(40).IsRequired();
            e.Property(a => a.Name).HasMaxLength(200).IsRequired();
            e.Property(a => a.Manufacturer).HasMaxLength(120);
            e.Property(a => a.Model).HasMaxLength(120);
            e.Property(a => a.SerialNumber).HasMaxLength(120);
            e.Property(a => a.LocationWithinFacility).HasMaxLength(200);
            e.Property(a => a.TechnicalNotes).HasMaxLength(2000);
            ConfigureRowVersion(e.Property(a => a.RowVersion), isSqlServer);

            e.HasIndex(a => new { a.OrganizationId, a.AssetTag }).IsUnique();
            e.HasIndex(a => new { a.OrganizationId, a.FacilityId, a.Category, a.Status });
            e.HasQueryFilter(a => a.OrganizationId == CurrentOrgId);

            e.HasOne(a => a.Facility)
                .WithMany(f => f.Assets)
                .HasForeignKey(a => a.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // AssetMaintenanceRecord
        builder.Entity<AssetMaintenanceRecord>(e =>
        {
            e.ToTable("AssetMaintenanceRecords");
            e.Property(m => m.MaintenanceType).HasMaxLength(120).IsRequired();
            e.Property(m => m.Summary).HasMaxLength(2000).IsRequired();
            e.Property(m => m.WorkOrderReference).HasMaxLength(80);
            e.HasIndex(m => new { m.OrganizationId, m.AssetId, m.PerformedAt });
            e.HasQueryFilter(m => m.OrganizationId == CurrentOrgId);

            e.HasOne(m => m.Asset)
                .WithMany(a => a.MaintenanceRecords)
                .HasForeignKey(m => m.AssetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Inspection
        builder.Entity<Inspection>(e =>
        {
            e.ToTable("Inspections");
            e.Property(i => i.InspectionNumber).HasMaxLength(40).IsRequired();
            e.Property(i => i.Title).HasMaxLength(200).IsRequired();
            e.Property(i => i.ScopeSummary).HasMaxLength(1500);
            e.Property(i => i.SummaryNotes).HasMaxLength(4000);
            e.Property(i => i.ReviewNotes).HasMaxLength(2000);
            ConfigureRowVersion(e.Property(i => i.RowVersion), isSqlServer);

            e.HasIndex(i => new { i.OrganizationId, i.InspectionNumber }).IsUnique();
            e.HasIndex(i => new { i.OrganizationId, i.FacilityId, i.Status, i.ScheduledDate });
            e.HasQueryFilter(i => i.OrganizationId == CurrentOrgId);

            e.HasOne(i => i.Facility)
                .WithMany(f => f.Inspections)
                .HasForeignKey(i => i.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(i => i.Template)
                .WithMany()
                .HasForeignKey(i => i.TemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(i => i.SpawnedNextInspection)
                .WithMany()
                .HasForeignKey(i => i.SpawnedNextInspectionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // InspectionAsset
        builder.Entity<InspectionAsset>(e =>
        {
            e.ToTable("InspectionAssets");
            e.HasKey(ia => new { ia.InspectionId, ia.AssetId });
            e.HasIndex(ia => new { ia.OrganizationId, ia.AssetId });
            e.HasQueryFilter(ia => ia.OrganizationId == CurrentOrgId);

            e.HasOne(ia => ia.Inspection)
                .WithMany(i => i.InspectionAssets)
                .HasForeignKey(ia => ia.InspectionId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(ia => ia.Asset)
                .WithMany(a => a.InspectionLinks)
                .HasForeignKey(ia => ia.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // InspectionItem
        builder.Entity<InspectionItem>(e =>
        {
            e.ToTable("InspectionItems");
            e.Property(ii => ii.Prompt).HasMaxLength(500).IsRequired();
            e.Property(ii => ii.ObservationNotes).HasMaxLength(2000);
            e.HasIndex(ii => new { ii.OrganizationId, ii.InspectionId, ii.SortOrder });
            e.HasQueryFilter(ii => ii.OrganizationId == CurrentOrgId);

            e.HasOne(ii => ii.Inspection)
                .WithMany(i => i.Items)
                .HasForeignKey(ii => ii.InspectionId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(ii => ii.Asset)
                .WithMany()
                .HasForeignKey(ii => ii.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // RiskScoringConfig
        builder.Entity<RiskScoringConfig>(e =>
        {
            e.ToTable("RiskScoringConfigs");
            e.Property(c => c.Notes).HasMaxLength(500);
            e.HasIndex(c => new { c.OrganizationId, c.Version }).IsUnique();
            e.HasIndex(c => new { c.OrganizationId, c.IsActive });
            e.HasQueryFilter(c => c.OrganizationId == CurrentOrgId);

            e.HasOne(c => c.Organization)
                .WithMany(o => o.ScoringConfigs)
                .HasForeignKey(c => c.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // RiskFinding
        builder.Entity<RiskFinding>(e =>
        {
            e.ToTable("RiskFindings");
            e.Property(r => r.FindingCode).HasMaxLength(40).IsRequired();
            e.Property(r => r.Title).HasMaxLength(200).IsRequired();
            e.Property(r => r.Description).HasMaxLength(4000).IsRequired();
            e.Property(r => r.CurrentExplanation).HasMaxLength(1500).IsRequired();
            e.Property(r => r.RecommendedAction).HasMaxLength(2000).IsRequired();
            ConfigureRowVersion(e.Property(r => r.RowVersion), isSqlServer);

            e.HasIndex(r => new { r.OrganizationId, r.FindingCode }).IsUnique();
            e.HasIndex(r => new { r.OrganizationId, r.FacilityId, r.CurrentLevel, r.Status });
            e.HasIndex(r => new { r.OrganizationId, r.Category, r.IdentifiedAt });
            e.HasQueryFilter(r => r.OrganizationId == CurrentOrgId);

            e.HasOne(r => r.Facility)
                .WithMany(f => f.RiskFindings)
                .HasForeignKey(r => r.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(r => r.Asset)
                .WithMany(a => a.RiskFindings)
                .HasForeignKey(r => r.AssetId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(r => r.Inspection)
                .WithMany(i => i.RiskFindings)
                .HasForeignKey(r => r.InspectionId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(r => r.InspectionItem)
                .WithMany()
                .HasForeignKey(r => r.InspectionItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // RiskAssessment (append-only)
        builder.Entity<RiskAssessment>(e =>
        {
            e.ToTable("RiskAssessments");
            e.Property(ra => ra.Explanation).HasMaxLength(1500).IsRequired();
            e.Property(ra => ra.Rationale).HasMaxLength(2000).IsRequired();
            e.Property(ra => ra.EvidenceNotes).HasMaxLength(2000);
            e.HasIndex(ra => new { ra.OrganizationId, ra.RiskFindingId, ra.AssessedAt });
            e.HasQueryFilter(ra => ra.OrganizationId == CurrentOrgId);

            e.HasOne(ra => ra.RiskFinding)
                .WithMany(r => r.Assessments)
                .HasForeignKey(ra => ra.RiskFindingId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(ra => ra.RiskScoringConfig)
                .WithMany()
                .HasForeignKey(ra => ra.RiskScoringConfigId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // CorrectiveAction
        builder.Entity<CorrectiveAction>(e =>
        {
            e.ToTable("CorrectiveActions");
            e.Property(a => a.ActionCode).HasMaxLength(40).IsRequired();
            e.Property(a => a.Title).HasMaxLength(200).IsRequired();
            e.Property(a => a.Description).HasMaxLength(4000).IsRequired();
            e.Property(a => a.CompletionNotes).HasMaxLength(4000);
            e.Property(a => a.VerificationNotes).HasMaxLength(2000);
            e.Property(a => a.RejectionReason).HasMaxLength(2000);
            e.Property(a => a.CancellationReason).HasMaxLength(2000);
            ConfigureRowVersion(e.Property(a => a.RowVersion), isSqlServer);

            e.HasIndex(a => new { a.OrganizationId, a.ActionCode }).IsUnique();
            e.HasIndex(a => new { a.OrganizationId, a.FacilityId, a.Status, a.DueDate });
            e.HasIndex(a => new { a.OrganizationId, a.AssignedToUserId, a.Status });
            e.HasIndex(a => new { a.OrganizationId, a.IsOverdue, a.EscalationLevel });
            e.HasIndex(a => new { a.Status, a.DueDate, a.IsOverdue });
            e.HasQueryFilter(a => a.OrganizationId == CurrentOrgId);

            e.HasOne(a => a.Facility)
                .WithMany(f => f.CorrectiveActions)
                .HasForeignKey(a => a.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(a => a.RiskFinding)
                .WithMany(r => r.CorrectiveActions)
                .HasForeignKey(a => a.RiskFindingId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(a => a.DependsOnAction)
                .WithMany()
                .HasForeignKey(a => a.DependsOnActionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ActionComment
        builder.Entity<ActionComment>(e =>
        {
            e.ToTable("ActionComments");
            e.Property(c => c.Body).HasMaxLength(2000).IsRequired();
            e.HasIndex(c => new { c.OrganizationId, c.CorrectiveActionId, c.CreatedAt });
            e.HasQueryFilter(c => c.OrganizationId == CurrentOrgId);

            e.HasOne(c => c.CorrectiveAction)
                .WithMany(a => a.Comments)
                .HasForeignKey(c => c.CorrectiveActionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ActionHistory (append-only)
        builder.Entity<ActionHistory>(e =>
        {
            e.ToTable("ActionHistory");
            e.Property(h => h.Comment).HasMaxLength(2000);
            e.HasIndex(h => new { h.OrganizationId, h.CorrectiveActionId, h.ChangedAt });
            e.HasQueryFilter(h => h.OrganizationId == CurrentOrgId);

            e.HasOne(h => h.CorrectiveAction)
                .WithMany(a => a.History)
                .HasForeignKey(h => h.CorrectiveActionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Attachment
        builder.Entity<Attachment>(e =>
        {
            e.ToTable("Attachments");
            e.Property(at => at.OriginalFileName).HasMaxLength(260).IsRequired();
            e.Property(at => at.StoredFileKey).HasMaxLength(300).IsRequired();
            e.Property(at => at.ContentType).HasMaxLength(150).IsRequired();
            e.Property(at => at.Sha256Hash).HasMaxLength(64).IsRequired();
            e.HasIndex(at => new { at.OrganizationId, at.EntityType, at.EntityId });
            e.HasQueryFilter(at => at.OrganizationId == CurrentOrgId);
        });

        // IdempotencyRecord (short-lived duplicate-POST suppression for unreliable networks)
        builder.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("IdempotencyRecords");
            e.Property(i => i.RouteKey).HasMaxLength(100).IsRequired();
            e.Property(i => i.IdempotencyKey).HasMaxLength(128).IsRequired();
            e.Property(i => i.ResponseJson).IsRequired();
            e.HasIndex(i => new { i.OrganizationId, i.UserId, i.RouteKey, i.IdempotencyKey }).IsUnique();
            e.HasIndex(i => i.CreatedAt);
            e.HasQueryFilter(i => i.OrganizationId == CurrentOrgId);
        });

        // AuditLog (append-only)
        builder.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLogs");
            e.Property(al => al.UserEmail).HasMaxLength(256);
            e.Property(al => al.ActionType).HasMaxLength(100).IsRequired();
            e.Property(al => al.EntityType).HasMaxLength(100).IsRequired();
            e.Property(al => al.EntityId).HasMaxLength(100).IsRequired();
            e.Property(al => al.CorrelationId).HasMaxLength(80);
            e.Property(al => al.IpAddress).HasMaxLength(64);
            e.HasIndex(al => new { al.OrganizationId, al.OccurredAt });
            e.HasIndex(al => new { al.EntityType, al.EntityId });
            e.HasIndex(al => new { al.OrganizationId, al.ActionType });
        });

        // Notifications (scoped per recipient + tenant)
        builder.Entity<Notification>(e =>
        {
            e.ToTable("Notifications");
            e.Property(n => n.Title).HasMaxLength(160).IsRequired();
            e.Property(n => n.Message).HasMaxLength(1000).IsRequired();
            e.Property(n => n.LinkUrl).HasMaxLength(300);
            e.HasIndex(n => new { n.OrganizationId, n.RecipientUserId, n.IsRead, n.CreatedAt });
            e.HasQueryFilter(n => n.OrganizationId == CurrentOrgId);

            e.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(n => n.RecipientUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // NotificationPreferences (1 row per user per tenant)
        builder.Entity<NotificationPreference>(e =>
        {
            e.ToTable("NotificationPreferences");
            e.HasIndex(p => new { p.OrganizationId, p.UserId }).IsUnique();
            e.HasQueryFilter(p => p.OrganizationId == CurrentOrgId);

            e.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Custom Inspection Templates
        builder.Entity<InspectionTemplate>(e =>
        {
            e.ToTable("InspectionTemplates");
            e.Property(t => t.Name).HasMaxLength(160).IsRequired();
            e.Property(t => t.Description).HasMaxLength(600);
            ConfigureRowVersion(e.Property(t => t.RowVersion), isSqlServer);
            e.HasIndex(t => new { t.OrganizationId, t.Name }).IsUnique();
            e.HasIndex(t => new { t.OrganizationId, t.IsActive, t.InspectionType });
            e.HasQueryFilter(t => t.OrganizationId == CurrentOrgId);
        });

        builder.Entity<InspectionTemplateItem>(e =>
        {
            e.ToTable("InspectionTemplateItems");
            e.Property(i => i.Prompt).HasMaxLength(500).IsRequired();
            e.HasIndex(i => new { i.OrganizationId, i.TemplateId, i.SortOrder });
            e.HasQueryFilter(i => i.OrganizationId == CurrentOrgId);

            e.HasOne(i => i.Template)
                .WithMany(t => t.Items)
                .HasForeignKey(i => i.TemplateId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Per-Organization Escalation Policy
        builder.Entity<EscalationPolicy>(e =>
        {
            e.ToTable("EscalationPolicies");
            e.Property(p => p.Notes).HasMaxLength(500);
            ConfigureRowVersion(e.Property(p => p.RowVersion), isSqlServer);
            e.HasIndex(p => p.OrganizationId).IsUnique();
            e.HasQueryFilter(p => p.OrganizationId == CurrentOrgId);

            e.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(p => p.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Fire-Protection Impairment Permits (Red-Tag Permits)
        builder.Entity<ImpairmentPermit>(e =>
        {
            e.ToTable("ImpairmentPermits");
            e.Property(p => p.PermitCode).HasMaxLength(40).IsRequired();
            e.Property(p => p.SystemAffected).HasMaxLength(160).IsRequired();
            e.Property(p => p.Reason).HasMaxLength(1500).IsRequired();
            e.Property(p => p.FireWatchOwner).HasMaxLength(120);
            e.Property(p => p.Precautions).HasMaxLength(2000).IsRequired();
            e.Property(p => p.RestorationNotes).HasMaxLength(1500);
            e.Property(p => p.CancellationReason).HasMaxLength(1000);
            ConfigureRowVersion(e.Property(p => p.RowVersion), isSqlServer);
            e.HasIndex(p => new { p.OrganizationId, p.PermitCode }).IsUnique();
            e.HasIndex(p => new { p.OrganizationId, p.FacilityId, p.Status, p.ExpectedRestoreAt });
            e.HasQueryFilter(p => p.OrganizationId == CurrentOrgId);

            e.HasOne(p => p.Facility)
                .WithMany()
                .HasForeignKey(p => p.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(p => p.Asset)
                .WithMany()
                .HasForeignKey(p => p.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Check constraints for domain data integrity on SQL Server
        if (isSqlServer)
        {
            builder.Entity<RiskFinding>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_RiskFindings_Likelihood", "[CurrentLikelihood] BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_RiskFindings_Severity", "[CurrentSeverity] BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_RiskFindings_Score", "[CurrentScore] = [CurrentLikelihood] * [CurrentSeverity]");
            });
            builder.Entity<RiskAssessment>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_RiskAssessments_Likelihood", "[Likelihood] BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_RiskAssessments_Severity", "[Severity] BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_RiskAssessments_Score", "[CalculatedScore] = [Likelihood] * [Severity]");
            });
            builder.Entity<CorrectiveAction>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_CorrectiveActions_Progress", "[ProgressPercent] BETWEEN 0 AND 100");
                t.HasCheckConstraint("CK_CorrectiveActions_Escalation", "[EscalationLevel] BETWEEN 0 AND 3");
            });
            builder.Entity<Inspection>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_Inspections_Recurrence", "[RecurrenceIntervalDays] IS NULL OR [RecurrenceIntervalDays] BETWEEN 7 AND 365");
            });
            builder.Entity<EscalationPolicy>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_EscalationPolicies_Tier1", "[Tier1MaxDays] BETWEEN 1 AND 180");
                t.HasCheckConstraint("CK_EscalationPolicies_Tier2", "[Tier2MaxDays] > [Tier1MaxDays] AND [Tier2MaxDays] <= 365");
                t.HasCheckConstraint("CK_EscalationPolicies_Reminder", "[ReminderLeadDays] BETWEEN 0 AND 30");
            });
        }
    }

    private static void ConfigureRowVersion(
        Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<byte[]> prop,
        bool isSqlServer)
    {
        if (isSqlServer)
        {
            prop.IsRowVersion().IsConcurrencyToken();
        }
        else
        {
            prop.IsConcurrencyToken().HasDefaultValueSql("X'01'");
        }
    }
}
