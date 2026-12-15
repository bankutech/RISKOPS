using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class RiskScoringConfig : AuditableEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public int Version { get; set; } = 1;
    public int LowMax { get; set; } = 4;
    public int ModerateMax { get; set; } = 9;
    public int HighMax { get; set; } = 16;
    public int CriticalMin { get; set; } = 17;
    public int LowSlaDays { get; set; } = 90;
    public int ModerateSlaDays { get; set; } = 60;
    public int HighSlaDays { get; set; } = 30;
    public int CriticalSlaDays { get; set; } = 7;
    public bool IsActive { get; set; } = true;
    public Guid CreatedById { get; set; }
    public string? Notes { get; set; }

    public Organization Organization { get; set; } = null!;
}

public class RiskFinding : TenantAuditableEntity
{
    public string FindingCode { get; set; } = string.Empty;
    public Guid FacilityId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? InspectionId { get; set; }
    public Guid? InspectionItemId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public RiskCategory Category { get; set; }
    public RiskFindingStatus Status { get; set; } = RiskFindingStatus.Open;

    // Server-calculated current assessment snapshot (always derived by RiskScoringEngine)
    public int CurrentLikelihood { get; set; }
    public int CurrentSeverity { get; set; }
    public int CurrentScore { get; set; }
    public RiskLevel CurrentLevel { get; set; }
    public string CurrentExplanation { get; set; } = string.Empty;
    public int ScoringConfigVersion { get; set; }

    public string RecommendedAction { get; set; } = string.Empty;
    public DateTime IdentifiedAt { get; set; } = DateTime.UtcNow;
    public Guid IdentifiedById { get; set; }
    public DateTime? LastAssessedAt { get; set; }

    public Facility Facility { get; set; } = null!;
    public Asset? Asset { get; set; }
    public Inspection? Inspection { get; set; }
    public InspectionItem? InspectionItem { get; set; }
    public ICollection<RiskAssessment> Assessments { get; set; } = new List<RiskAssessment>();
    public ICollection<CorrectiveAction> CorrectiveActions { get; set; } = new List<CorrectiveAction>();
}

/// <summary>
/// Append-only history of every risk assessment and reassessment performed on a finding.
/// </summary>
public class RiskAssessment : BaseEntity, ITenantEntity, IAppendOnly
{
    public Guid OrganizationId { get; set; }
    public Guid RiskFindingId { get; set; }
    public Guid RiskScoringConfigId { get; set; }
    public int ScoringConfigVersion { get; set; }
    public AssessmentType Type { get; set; }
    public int Likelihood { get; set; }
    public int Severity { get; set; }
    public int CalculatedScore { get; set; }
    public RiskLevel RiskLevel { get; set; }
    public string Explanation { get; set; } = string.Empty;
    public string Rationale { get; set; } = string.Empty;
    public string? EvidenceNotes { get; set; }
    public Guid AssessedById { get; set; }
    public DateTime AssessedAt { get; set; } = DateTime.UtcNow;

    public RiskFinding RiskFinding { get; set; } = null!;
    public RiskScoringConfig RiskScoringConfig { get; set; } = null!;
}
