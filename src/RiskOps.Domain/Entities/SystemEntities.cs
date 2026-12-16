using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class Attachment : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public AttachmentEntityType EntityType { get; set; }
    public Guid EntityId { get; set; }
    public Guid? FacilityId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256Hash { get; set; } = string.Empty;
    public StorageProviderType StorageProvider { get; set; } = StorageProviderType.Local;
    public Guid UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Immutable append-only audit log for security-relevant and business-critical events.
/// </summary>
public class AuditLog : BaseEntity, IAppendOnly
{
    public Guid? OrganizationId { get; set; }
    public Guid? FacilityId { get; set; }
    public Guid? UserId { get; set; }
    public string? UserEmail { get; set; }
    public string ActionType { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? PreviousValueJson { get; set; }
    public string? NewValueJson { get; set; }
    public string? MetadataJson { get; set; }
    public string? CorrelationId { get; set; }
    public string? IpAddress { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByIp { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedByIp { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? RevocationReason { get; set; }

    public bool IsActive => RevokedAt is null && DateTime.UtcNow < ExpiresAt;
}

/// <summary>
/// Optional idempotency record for safely retrying field creation requests over unreliable networks.
/// </summary>
public class IdempotencyRecord : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public string RouteKey { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public string ResponseJson { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
