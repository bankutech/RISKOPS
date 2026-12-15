namespace RiskOps.Domain.Common;

public interface IHasRowVersion
{
    byte[] RowVersion { get; set; }
}

public interface ITenantEntity
{
    Guid OrganizationId { get; set; }
}

/// <summary>
/// Marker interface for immutable append-only records (audit logs, assessment history, action history).
/// Enforced at save time by the EF Core interceptor.
/// </summary>
public interface IAppendOnly
{
}

public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
}

public abstract class AuditableEntity : BaseEntity
{
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public abstract class TenantAuditableEntity : AuditableEntity, ITenantEntity, IHasRowVersion
{
    public Guid OrganizationId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
