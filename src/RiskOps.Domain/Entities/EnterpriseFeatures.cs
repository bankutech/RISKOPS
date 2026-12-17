using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class Notification : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid RecipientUserId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public NotificationType Type { get; set; }
    public NotificationSeverity Severity { get; set; } = NotificationSeverity.Info;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? LinkUrl { get; set; }
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class NotificationPreference : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public bool InspectionAssignmentsEnabled { get; set; } = true;
    public bool ActionAssignmentsEnabled { get; set; } = true;
    public bool EscalationAlertsEnabled { get; set; } = true;
    public bool AnnouncementsEnabled { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class InspectionTemplate : TenantAuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public InspectionType InspectionType { get; set; } = InspectionType.Scheduled;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<InspectionTemplateItem> Items { get; set; } = new List<InspectionTemplateItem>();
}

public class InspectionTemplateItem : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid TemplateId { get; set; }
    public RiskCategory Category { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    public InspectionTemplate Template { get; set; } = null!;
}

public class EscalationPolicy : TenantAuditableEntity
{
    public int Tier1MaxDays { get; set; } = 7;
    public int Tier2MaxDays { get; set; } = 14;
    public int ReminderLeadDays { get; set; } = 3;
    public string? Notes { get; set; }
}

/// <summary>
/// Fire-protection or critical utility impairment ("Red-Tag Permit") tracking temporary outages,
/// fire-watch precautions, and verified restoration windows.
/// </summary>
public class ImpairmentPermit : TenantAuditableEntity
{
    public string PermitCode { get; set; } = string.Empty;
    public Guid FacilityId { get; set; }
    public Guid? AssetId { get; set; }
    public string SystemAffected { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public ImpairmentStatus Status { get; set; } = ImpairmentStatus.Scheduled;
    public bool FireWatchAssigned { get; set; }
    public string? FireWatchOwner { get; set; }
    public string Precautions { get; set; } = string.Empty;
    public DateTime ScheduledStartAt { get; set; }
    public DateTime ExpectedRestoreAt { get; set; }
    public DateTime? ActivatedAt { get; set; }
    public DateTime? RestoredAt { get; set; }
    public string? RestorationNotes { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public Guid CreatedByUserId { get; set; }
    public Guid? RestoredByUserId { get; set; }

    public Facility Facility { get; set; } = null!;
    public Asset? Asset { get; set; }
}
