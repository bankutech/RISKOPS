using Microsoft.EntityFrameworkCore;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;

namespace RiskOps.Application.Abstractions;

public interface ICurrentUserService
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    Guid OrganizationId { get; }
    string? Email { get; }
    string? FullName { get; }
    IReadOnlyList<string> Roles { get; }
    string? CorrelationId { get; }
    string? IpAddress { get; }
    bool IsInRole(string role);
    bool HasAnyRole(params string[] roles);
}

public interface IRiskOpsDbContext
{
    DbSet<Organization> Organizations { get; }
    DbSet<Facility> Facilities { get; }
    DbSet<FacilityManager> FacilityManagers { get; }
    DbSet<Asset> Assets { get; }
    DbSet<AssetMaintenanceRecord> AssetMaintenanceRecords { get; }
    DbSet<Inspection> Inspections { get; }
    DbSet<InspectionAsset> InspectionAssets { get; }
    DbSet<InspectionItem> InspectionItems { get; }
    DbSet<RiskScoringConfig> RiskScoringConfigs { get; }
    DbSet<RiskFinding> RiskFindings { get; }
    DbSet<RiskAssessment> RiskAssessments { get; }
    DbSet<CorrectiveAction> CorrectiveActions { get; }
    DbSet<ActionComment> ActionComments { get; }
    DbSet<ActionHistory> ActionHistories { get; }
    DbSet<Attachment> Attachments { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<IdempotencyRecord> IdempotencyRecords { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<NotificationPreference> NotificationPreferences { get; }
    DbSet<InspectionTemplate> InspectionTemplates { get; }
    DbSet<InspectionTemplateItem> InspectionTemplateItems { get; }
    DbSet<EscalationPolicy> EscalationPolicies { get; }
    DbSet<ImpairmentPermit> ImpairmentPermits { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record UserSummaryInfo(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string FullName,
    string? JobTitle,
    bool IsActive,
    IReadOnlyList<string> Roles,
    string? SecurityStamp = null);

public interface IUserDirectoryService
{
    Task<Dictionary<Guid, UserSummaryInfo>> GetUsersByIdsAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
    Task<UserSummaryInfo?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserSummaryInfo>> ListOrganizationUsersAsync(Guid organizationId, CancellationToken cancellationToken = default);
    Task<bool> UserExistsInOrganizationAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken = default);
    Task<HashSet<Guid>> GetExistingActiveUserIdsAsync(IEnumerable<Guid> userIds, Guid organizationId, CancellationToken cancellationToken = default);
}

public interface IAuditService
{
    Task LogAsync(
        string actionType,
        string entityType,
        string entityId,
        Guid? facilityId = null,
        object? previousValue = null,
        object? newValue = null,
        object? metadata = null,
        Guid? organizationIdOverride = null,
        Guid? userIdOverride = null,
        string? userEmailOverride = null,
        CancellationToken cancellationToken = default);
}

public interface ITokenService
{
    string GenerateAccessToken(UserSummaryInfo user);
    (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken();
    string HashRefreshToken(string rawToken);
}

public interface IUserSessionValidator
{
    Task<bool> IsSessionValidAsync(Guid userId, string? tokenSecurityStamp, CancellationToken cancellationToken = default);
    void InvalidateUser(Guid userId);
}

public sealed record StoredFileResult(
    string StoredFileKey,
    string Sha256Hash,
    StorageProviderType Provider);

public interface IFileStorageService
{
    StorageProviderType ProviderType { get; }
    Task<StoredFileResult> SaveAsync(Stream content, string extension, string contentType, CancellationToken cancellationToken = default);
    Task<Stream?> OpenReadAsync(string storedFileKey, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storedFileKey, CancellationToken cancellationToken = default);
}

public interface IReportService
{
    Task<byte[]> GenerateFacilityRiskReportPdfAsync(Guid? facilityId, DateTime? fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default);
    Task<byte[]> GenerateInspectionReportPdfAsync(Guid inspectionId, CancellationToken cancellationToken = default);
    Task<byte[]> GenerateCorrectiveActionsReportPdfAsync(Guid? facilityId, bool overdueOnly, DateTime? fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default);
    Task<byte[]> GenerateExecutiveSummaryPdfAsync(Guid? facilityId, DateTime? fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default);
    Task<byte[]> GenerateAssetMaintenanceReportPdfAsync(Guid? facilityId, bool overdueOnly, DateTime? fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default);
    Task<byte[]> GenerateHistoricalComparisonPdfAsync(Guid? facilityId, int windowDays, CancellationToken cancellationToken = default);
    Task<string> GenerateHistoricalComparisonCsvAsync(Guid? facilityId, int windowDays, CancellationToken cancellationToken = default);
}

public interface INotificationService
{
    Task NotifyUsersAsync(
        Guid organizationId,
        IEnumerable<Guid> recipientUserIds,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? linkUrl = null,
        Guid? createdByUserId = null,
        CancellationToken cancellationToken = default);

    Task NotifyRoleMembersAsync(
        Guid organizationId,
        IEnumerable<string> roleNames,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? linkUrl = null,
        Guid? excludeUserId = null,
        Guid? createdByUserId = null,
        CancellationToken cancellationToken = default);

    Task<int> BroadcastAnnouncementAsync(
        Guid organizationId,
        Guid senderUserId,
        string title,
        string message,
        NotificationSeverity severity,
        string? linkUrl = null,
        CancellationToken cancellationToken = default);
}

public interface IFacilityAccessService
{
    Task<HashSet<Guid>?> GetRestrictedFacilityIdsAsync(CancellationToken cancellationToken = default);
    Task EnsureFacilityAccessAsync(Guid facilityId, CancellationToken cancellationToken = default);
    Task EnsureActionAccessAsync(CorrectiveAction action, CancellationToken cancellationToken = default);
    void EnsureNotManagementReadOnly();
}
