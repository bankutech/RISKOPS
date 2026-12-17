using RiskOps.Domain.Enums;

namespace RiskOps.Application.DTOs;

// Notifications
public sealed record NotificationDto(
    Guid Id,
    NotificationType Type,
    NotificationSeverity Severity,
    string Title,
    string Message,
    string? LinkUrl,
    bool IsRead,
    DateTime? ReadAt,
    DateTime CreatedAt);

public sealed record NotificationListResponse(
    IReadOnlyList<NotificationDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasPreviousPage,
    bool HasNextPage,
    int UnreadCount);

public sealed record UnreadCountResponse(int UnreadCount);

public sealed record NotificationPreferenceDto(
    bool InspectionAssignmentsEnabled,
    bool ActionAssignmentsEnabled,
    bool EscalationAlertsEnabled,
    bool AnnouncementsEnabled,
    DateTime? UpdatedAt);

public sealed record UpdateNotificationPreferenceRequest(
    bool InspectionAssignmentsEnabled,
    bool ActionAssignmentsEnabled,
    bool EscalationAlertsEnabled,
    bool AnnouncementsEnabled);

public sealed record BroadcastAnnouncementRequest(
    string Title,
    string Message,
    NotificationSeverity Severity = NotificationSeverity.Info,
    string? LinkUrl = null);

public sealed record BroadcastAnnouncementResponse(int RecipientCount);

// Custom Inspection Templates
public sealed record InspectionTemplateItemDto(
    Guid Id,
    RiskCategory Category,
    string Prompt,
    int SortOrder);

public sealed record InspectionTemplateDto(
    Guid Id,
    string Name,
    InspectionType InspectionType,
    string? Description,
    bool IsActive,
    int UsageCount,
    IReadOnlyList<InspectionTemplateItemDto> Items,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record UpsertInspectionTemplateItemRequest(
    RiskCategory Category,
    string Prompt,
    int SortOrder);

public sealed record UpsertInspectionTemplateRequest(
    string Name,
    InspectionType InspectionType,
    string? Description,
    bool IsActive,
    IReadOnlyList<UpsertInspectionTemplateItemRequest> Items);

// Escalation Policy
public sealed record EscalationPolicyDto(
    int Tier1MaxDays,
    int Tier2MaxDays,
    int ReminderLeadDays,
    string? Notes,
    DateTime? UpdatedAt);

public sealed record UpdateEscalationPolicyRequest(
    int Tier1MaxDays,
    int Tier2MaxDays,
    int ReminderLeadDays,
    string? Notes);

// Advanced Risk Intelligence
public sealed record FacilityRiskRankingDto(
    int Rank,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    FacilityType Type,
    int WeightedRiskIndex,
    int OpenFindings,
    int CriticalFindings,
    int HighFindings,
    int OverdueActions,
    double AverageRiskScore);

public sealed record ReassessmentRecommendationDto(
    Guid RiskFindingId,
    string FindingCode,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    string Title,
    RiskLevel CurrentLevel,
    int CurrentScore,
    DateTime? LastAssessedAt,
    int DaysSinceAssessment,
    string Reason);

public sealed record HistoricalWindowFacilityRowDto(
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    int CurrentFindings,
    int PriorFindings,
    int CurrentHighCritical,
    int PriorHighCritical,
    int CurrentInspectionsApproved,
    int PriorInspectionsApproved,
    int CurrentActionsCompleted,
    int PriorActionsCompleted,
    double CurrentAvgScore,
    double PriorAvgScore,
    double AvgScoreDelta);

public sealed record RiskIntelligenceDto(
    double InspectionCompletionRatePct,
    double CapaOnTimeClosureRatePct,
    double AverageScoreReductionPct,
    int ReassessedFindingsCount,
    int OverdueMaintenanceAssetsCount,
    int UpcomingScheduledInspectionsCount,
    EscalationPolicyDto EscalationPolicy,
    IReadOnlyList<FacilityRiskRankingDto> FacilityRankings,
    IReadOnlyList<ReassessmentRecommendationDto> ReassessmentRecommendations,
    string IndexDisclaimer);

// Risk Scoring Threshold What-If Impact Preview
public sealed record ScoringBandShiftDto(
    RiskLevel FromLevel,
    RiskLevel ToLevel,
    int Count);

public sealed record ScoringImpactPreviewDto(
    int CurrentConfigVersion,
    int TotalOpenFindingsEvaluated,
    int UnchangedCount,
    int EscalatedCount,
    int DowngradedCount,
    IReadOnlyList<ScoringBandShiftDto> Shifts);

// Fire-Protection Impairment (Red-Tag Permit)
public sealed record ImpairmentPermitDto(
    Guid Id,
    string PermitCode,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    Guid? AssetId,
    string? AssetTag,
    string? AssetName,
    string SystemAffected,
    string Reason,
    ImpairmentStatus Status,
    bool FireWatchAssigned,
    string? FireWatchOwner,
    string Precautions,
    DateTime ScheduledStartAt,
    DateTime ExpectedRestoreAt,
    DateTime? ActivatedAt,
    DateTime? RestoredAt,
    string? RestorationNotes,
    DateTime? CancelledAt,
    string? CancellationReason,
    Guid CreatedByUserId,
    string CreatedByName,
    Guid? RestoredByUserId,
    string? RestoredByName,
    bool IsOverdue,
    IReadOnlyList<ImpairmentStatus> AllowedNextStates,
    string RowVersion,
    DateTime CreatedAt);

public sealed record CreateImpairmentPermitRequest(
    Guid FacilityId,
    Guid? AssetId,
    string SystemAffected,
    string Reason,
    bool FireWatchAssigned,
    string? FireWatchOwner,
    string Precautions,
    DateTime ScheduledStartAt,
    DateTime ExpectedRestoreAt,
    bool ActivateImmediately = false);

public sealed record RestoreImpairmentRequest(string RestorationNotes);
public sealed record CancelImpairmentRequest(string Reason);
