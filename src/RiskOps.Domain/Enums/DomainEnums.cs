namespace RiskOps.Domain.Enums;

public static class RoleNames
{
    public const string Administrator = "Administrator";
    public const string RiskEngineer = "RiskEngineer";
    public const string FacilityManager = "FacilityManager";
    public const string MaintenanceEngineer = "MaintenanceEngineer";
    public const string Management = "Management";

    public static readonly string[] All =
    [
        Administrator,
        RiskEngineer,
        FacilityManager,
        MaintenanceEngineer,
        Management
    ];
}

public enum FacilityType
{
    Manufacturing = 1,
    Warehouse = 2,
    ColdChain = 3,
    ChemicalStorage = 4,
    DataCenter = 5,
    Utilities = 6,
    OfficeCommercial = 7,
    LogisticsHub = 8
}

public enum FacilityStatus
{
    Active = 1,
    Commissioning = 2,
    UnderMaintenance = 3,
    Inactive = 4
}

public enum AssetCategory
{
    ElectricalInfrastructure = 1,
    FireProtection = 2,
    IndustrialMachinery = 3,
    WaterInfrastructure = 4,
    StorageFacility = 5,
    EmergencySystem = 6,
    BuildingInfrastructure = 7
}

public enum AssetStatus
{
    Operational = 1,
    Degraded = 2,
    UnderMaintenance = 3,
    OutOfService = 4,
    Decommissioned = 5
}

public enum AssetCriticality
{
    Low = 1,
    Medium = 2,
    High = 3,
    MissionCritical = 4
}

public enum MaintenanceOutcome
{
    Passed = 1,
    RepairsRequired = 2,
    Partial = 3,
    Deferred = 4
}

public enum InspectionType
{
    Scheduled = 1,
    AdHoc = 2,
    FollowUp = 3,
    Impairment = 4,
    NaturalHazardReadiness = 5
}

public enum InspectionStatus
{
    Draft = 1,
    InProgress = 2,
    Submitted = 3,
    UnderReview = 4,
    Approved = 5
}

public enum InspectionItemResponse
{
    Pending = 0,
    Pass = 1,
    Fail = 2,
    ObservationNeeded = 3,
    NotApplicable = 4
}

public enum RiskCategory
{
    FireProtection = 1,
    ElectricalHazard = 2,
    ProcessSafety = 3,
    NaturalHazard = 4,
    WaterDamage = 5,
    StructuralIntegrity = 6,
    StorageHazard = 7,
    EmergencyPreparedness = 8,
    HumanElement = 9,
    EquipmentBreakdown = 10
}

public enum RiskLevel
{
    Low = 1,
    Moderate = 2,
    High = 3,
    Critical = 4
}

public enum RiskFindingStatus
{
    Open = 1,
    InRemediation = 2,
    Mitigated = 3,
    Accepted = 4,
    Closed = 5
}

public enum AssessmentType
{
    Initial = 1,
    Reassessment = 2,
    PostMitigation = 3
}

public enum ActionPriority
{
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

public enum CorrectiveActionStatus
{
    Open = 1,
    Assigned = 2,
    InProgress = 3,
    PendingVerification = 4,
    Completed = 5,
    Reopened = 6,
    Cancelled = 7
}

public enum AttachmentEntityType
{
    Facility = 1,
    Asset = 2,
    Inspection = 3,
    RiskFinding = 4,
    CorrectiveAction = 5
}

public enum StorageProviderType
{
    Local = 1,
    AzureBlob = 2
}

public enum NotificationType
{
    InspectionAssigned = 1,
    InspectionSubmitted = 2,
    InspectionReviewed = 3,
    ActionAssigned = 4,
    ActionSubmitted = 5,
    ActionVerified = 6,
    ActionReopened = 7,
    ActionEscalated = 8,
    Announcement = 9,
    ImpairmentAlert = 10
}

public enum NotificationSeverity
{
    Info = 1,
    Warning = 2,
    Critical = 3
}

public enum ImpairmentStatus
{
    Scheduled = 1,
    Active = 2,
    Restored = 3,
    Cancelled = 4
}
