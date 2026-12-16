using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class Inspection : TenantAuditableEntity
{
    public string InspectionNumber { get; set; } = string.Empty;
    public Guid FacilityId { get; set; }
    public Guid LeadInspectorId { get; set; }
    public Guid? ReviewedById { get; set; }
    public string Title { get; set; } = string.Empty;
    public InspectionType Type { get; set; }
    public InspectionStatus Status { get; set; } = InspectionStatus.Draft;
    public DateTime ScheduledDate { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? ScopeSummary { get; set; }
    public string? SummaryNotes { get; set; }
    public string? ReviewNotes { get; set; }
    public Guid? TemplateId { get; set; }
    public int? RecurrenceIntervalDays { get; set; }
    public DateTime? NextScheduledDate { get; set; }
    public Guid? SpawnedNextInspectionId { get; set; }

    public Facility Facility { get; set; } = null!;
    public InspectionTemplate? Template { get; set; }
    public Inspection? SpawnedNextInspection { get; set; }
    public ICollection<InspectionAsset> InspectionAssets { get; set; } = new List<InspectionAsset>();
    public ICollection<InspectionItem> Items { get; set; } = new List<InspectionItem>();
    public ICollection<RiskFinding> RiskFindings { get; set; } = new List<RiskFinding>();
}

public class InspectionAsset : ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid InspectionId { get; set; }
    public Guid AssetId { get; set; }

    public Inspection Inspection { get; set; } = null!;
    public Asset Asset { get; set; } = null!;
}

public class InspectionItem : AuditableEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid InspectionId { get; set; }
    public Guid? AssetId { get; set; }
    public RiskCategory Category { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public InspectionItemResponse Response { get; set; } = InspectionItemResponse.Pending;
    public string? ObservationNotes { get; set; }
    public int SortOrder { get; set; }

    public Inspection Inspection { get; set; } = null!;
    public Asset? Asset { get; set; }
}
