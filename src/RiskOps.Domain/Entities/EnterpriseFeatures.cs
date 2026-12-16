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
