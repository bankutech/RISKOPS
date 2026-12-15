using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class Asset : TenantAuditableEntity
{
    public Guid FacilityId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public AssetCategory Category { get; set; }
    public AssetStatus Status { get; set; } = AssetStatus.Operational;
    public AssetCriticality Criticality { get; set; } = AssetCriticality.Medium;
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public string? LocationWithinFacility { get; set; }
    public DateTime? InstalledAt { get; set; }
    public DateTime? LastMaintenanceAt { get; set; }
    public DateTime? NextMaintenanceAt { get; set; }
    public string? TechnicalNotes { get; set; }

    public Facility Facility { get; set; } = null!;
    public ICollection<AssetMaintenanceRecord> MaintenanceRecords { get; set; } = new List<AssetMaintenanceRecord>();
    public ICollection<InspectionAsset> InspectionLinks { get; set; } = new List<InspectionAsset>();
    public ICollection<RiskFinding> RiskFindings { get; set; } = new List<RiskFinding>();
}

public class AssetMaintenanceRecord : AuditableEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid AssetId { get; set; }
    public Guid PerformedByUserId { get; set; }
    public DateTime PerformedAt { get; set; }
    public string MaintenanceType { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public MaintenanceOutcome Outcome { get; set; }
    public DateTime? NextDueAt { get; set; }
    public string? WorkOrderReference { get; set; }

    public Asset Asset { get; set; } = null!;
}
