using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class Facility : TenantAuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public FacilityType Type { get; set; }
    public FacilityStatus Status { get; set; } = FacilityStatus.Active;
    public string AddressLine { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string StateProvince { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public decimal FloorAreaSqMeters { get; set; }
    public int? YearBuilt { get; set; }
    public int? OccupantCount { get; set; }
    public string? PrimaryOperations { get; set; }
    public string? Notes { get; set; }

    public Organization Organization { get; set; } = null!;
    public ICollection<FacilityManager> FacilityManagers { get; set; } = new List<FacilityManager>();
    public ICollection<Asset> Assets { get; set; } = new List<Asset>();
    public ICollection<Inspection> Inspections { get; set; } = new List<Inspection>();
    public ICollection<RiskFinding> RiskFindings { get; set; } = new List<RiskFinding>();
    public ICollection<CorrectiveAction> CorrectiveActions { get; set; } = new List<CorrectiveAction>();
}

public class FacilityManager : ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid FacilityId { get; set; }
    public Guid UserId { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

    public Facility Facility { get; set; } = null!;
}
