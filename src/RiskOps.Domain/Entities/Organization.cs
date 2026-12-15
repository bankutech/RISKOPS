using RiskOps.Domain.Common;

namespace RiskOps.Domain.Entities;

public class Organization : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string HeadquartersLocation { get; set; } = string.Empty;
    public string? ContactEmail { get; set; }
    public string? Description { get; set; }
    public bool IsDemoData { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Facility> Facilities { get; set; } = new List<Facility>();
    public ICollection<RiskScoringConfig> ScoringConfigs { get; set; } = new List<RiskScoringConfig>();
}
