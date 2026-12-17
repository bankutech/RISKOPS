using RiskOps.Domain.Enums;

namespace RiskOps.Application.DTOs;

// Inspections
public sealed record InspectionSummaryDto(
    Guid Id,
    string InspectionNumber,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    string Title,
    InspectionType Type,
    InspectionStatus Status,
    Guid LeadInspectorId,
    string LeadInspectorName,
    Guid? ReviewedById,
    string? ReviewedByName,
    DateTime ScheduledDate,
    DateTime? StartedAt,
    DateTime? SubmittedAt,
    DateTime? ApprovedAt,
    int AssetCount,
    int ItemCount,
    int FailedItemCount,
    int FindingsCount,
    int? RecurrenceIntervalDays = null,
    DateTime? NextScheduledDate = null);

public sealed record InspectionItemDto(
    Guid Id,
    Guid InspectionId,
    Guid? AssetId,
    string? AssetTag,
    string? AssetName,
    RiskCategory Category,
    string Prompt,
    InspectionItemResponse Response,
    string? ObservationNotes,
    int SortOrder);

public sealed record InspectionAssetRefDto(Guid Id, string AssetTag, string Name, AssetCategory Category);

public sealed record InspectionDetailDto(
    Guid Id,
    string InspectionNumber,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    string Title,
    InspectionType Type,
    InspectionStatus Status,
    Guid LeadInspectorId,
    string LeadInspectorName,
    Guid? ReviewedById,
    string? ReviewedByName,
    DateTime ScheduledDate,
    DateTime? StartedAt,
    DateTime? SubmittedAt,
    DateTime? ReviewedAt,
    DateTime? ApprovedAt,
    string? ScopeSummary,
    string? SummaryNotes,
    string? ReviewNotes,
    IReadOnlyList<InspectionAssetRefDto> Assets,
    IReadOnlyList<InspectionItemDto> Items,
    IReadOnlyList<RiskFindingSummaryDto> RiskFindings,
    IReadOnlyList<InspectionStatus> AllowedNextStates,
    string RowVersion,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    Guid? TemplateId = null,
    string? TemplateName = null,
    int? RecurrenceIntervalDays = null,
    DateTime? NextScheduledDate = null,
    Guid? SpawnedNextInspectionId = null);

public sealed record CreateInspectionRequest(
    Guid FacilityId,
    string Title,
    InspectionType Type,
    DateTime ScheduledDate,
    Guid? LeadInspectorId,
    string? ScopeSummary,
    IReadOnlyList<Guid>? AssetIds,
    bool PopulateDefaultChecklist = true,
    Guid? TemplateId = null,
    int? RecurrenceIntervalDays = null);

public sealed record UpdateInspectionRequest(
    string Title,
    InspectionType Type,
    DateTime ScheduledDate,
    Guid LeadInspectorId,
    string? ScopeSummary,
    string? SummaryNotes,
    IReadOnlyList<Guid>? AssetIds,
    string? RowVersion,
    int? RecurrenceIntervalDays = null);

public sealed record UpsertInspectionItemRequest(
    Guid? AssetId,
    RiskCategory Category,
    string Prompt,
    InspectionItemResponse Response,
    string? ObservationNotes,
    int SortOrder);

public sealed record InspectionReviewRequest(string? ReviewNotes);

// Risk Findings & Assessments
public sealed record RiskFindingSummaryDto(
    Guid Id,
    string FindingCode,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    Guid? AssetId,
    string? AssetTag,
    string? AssetName,
    Guid? InspectionId,
    string? InspectionNumber,
    string Title,
    RiskCategory Category,
    RiskFindingStatus Status,
    int CurrentLikelihood,
    int CurrentSeverity,
    int CurrentScore,
    RiskLevel CurrentLevel,
    int OpenActionsCount,
    DateTime IdentifiedAt,
    DateTime? LastAssessedAt);

public sealed record RiskAssessmentDto(
    Guid Id,
    Guid RiskFindingId,
    int ScoringConfigVersion,
    AssessmentType Type,
    int Likelihood,
    int Severity,
    int CalculatedScore,
    RiskLevel RiskLevel,
    string Explanation,
    string Rationale,
    string? EvidenceNotes,
    Guid AssessedById,
    string AssessedByName,
    DateTime AssessedAt);

public sealed record RiskFindingDetailDto(
    Guid Id,
    string FindingCode,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    Guid? AssetId,
    string? AssetTag,
    string? AssetName,
    Guid? InspectionId,
    string? InspectionNumber,
    Guid? InspectionItemId,
    string Title,
    string Description,
    RiskCategory Category,
    RiskFindingStatus Status,
    int CurrentLikelihood,
    int CurrentSeverity,
    int CurrentScore,
    RiskLevel CurrentLevel,
    string CurrentExplanation,
    int ScoringConfigVersion,
    string RecommendedAction,
    DateTime IdentifiedAt,
    Guid IdentifiedById,
    string IdentifiedByName,
    DateTime? LastAssessedAt,
    IReadOnlyList<RiskAssessmentDto> AssessmentHistory,
    IReadOnlyList<CorrectiveActionSummaryDto> CorrectiveActions,
    string ScoreDisclaimer,
    string RowVersion,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record CreateRiskFindingRequest(
    Guid FacilityId,
    Guid? AssetId,
    Guid? InspectionId,
    Guid? InspectionItemId,
    string Title,
    string Description,
    RiskCategory Category,
    int Likelihood,
    int Severity,
    string AssessmentRationale,
    string? EvidenceNotes,
    string RecommendedAction);

public sealed record AssessRiskRequest(
    int Likelihood,
    int Severity,
    AssessmentType Type,
    string Rationale,
    string? EvidenceNotes,
    RiskFindingStatus? UpdateFindingStatus);

public sealed record UpdateRiskFindingRequest(
    string Title,
    string Description,
    RiskCategory Category,
    RiskFindingStatus Status,
    string RecommendedAction,
    string? RowVersion);

// Corrective Actions
public sealed record CorrectiveActionSummaryDto(
    Guid Id,
    string ActionCode,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    Guid RiskFindingId,
    string RiskFindingCode,
    string RiskFindingTitle,
    RiskLevel RiskLevel,
    string Title,
    ActionPriority Priority,
    CorrectiveActionStatus Status,
    Guid? AssignedToUserId,
    string? AssignedToName,
    DateTime DueDate,
    int ProgressPercent,
    bool IsOverdue,
    int EscalationLevel,
    DateTime? CompletedAt,
    DateTime CreatedAt,
    Guid? DependsOnActionId = null,
    string? DependsOnActionCode = null,
    CorrectiveActionStatus? DependsOnActionStatus = null);

public sealed record ActionCommentDto(
    Guid Id,
    Guid CorrectiveActionId,
    Guid AuthorUserId,
    string AuthorName,
    string Body,
    bool IsTechnicalNote,
    DateTime CreatedAt);

public sealed record ActionHistoryDto(
    Guid Id,
    Guid CorrectiveActionId,
    CorrectiveActionStatus? FromStatus,
    CorrectiveActionStatus ToStatus,
    Guid ChangedByUserId,
    string ChangedByName,
    string? Comment,
    DateTime ChangedAt);

public sealed record CorrectiveActionDetailDto(
    Guid Id,
    string ActionCode,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    Guid RiskFindingId,
    string RiskFindingCode,
    string RiskFindingTitle,
    int RiskScore,
    RiskLevel RiskLevel,
    string Title,
    string Description,
    ActionPriority Priority,
    CorrectiveActionStatus Status,
    Guid? AssignedToUserId,
    string? AssignedToName,
    Guid CreatedByUserId,
    string CreatedByName,
    Guid? VerifiedByUserId,
    string? VerifiedByName,
    DateTime DueDate,
    DateTime? StartedAt,
    DateTime? SubmittedForVerificationAt,
    DateTime? CompletedAt,
    DateTime? VerifiedAt,
    DateTime? CancelledAt,
    int ProgressPercent,
    string? CompletionNotes,
    string? VerificationNotes,
    string? RejectionReason,
    string? CancellationReason,
    bool IsOverdue,
    int EscalationLevel,
    DateTime? LastEscalatedAt,
    IReadOnlyList<ActionCommentDto> Comments,
    IReadOnlyList<ActionHistoryDto> History,
    IReadOnlyList<CorrectiveActionStatus> AllowedNextStates,
    string RowVersion,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    Guid? DependsOnActionId = null,
    string? DependsOnActionCode = null,
    string? DependsOnActionTitle = null,
    CorrectiveActionStatus? DependsOnActionStatus = null,
    bool IsBlockedByDependency = false);

public sealed record CreateCorrectiveActionRequest(
    Guid RiskFindingId,
    string Title,
    string Description,
    ActionPriority Priority,
    DateTime DueDate,
    Guid? AssignedToUserId,
    Guid? DependsOnActionId = null);

public sealed record AssignActionRequest(Guid AssignedToUserId, string? Comment);
public sealed record ProgressActionRequest(int ProgressPercent, string? Comment);
public sealed record CompleteActionRequest(string CompletionNotes);
public sealed record VerifyActionRequest(string? VerificationNotes);
public sealed record RejectActionRequest(string Reason);
public sealed record CancelActionRequest(string Reason);
public sealed record AddActionCommentRequest(string Body, bool IsTechnicalNote = false);

// Attachments & Audit
public sealed record AttachmentDto(
    Guid Id,
    AttachmentEntityType EntityType,
    Guid EntityId,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256Hash,
    StorageProviderType StorageProvider,
    Guid UploadedByUserId,
    string UploadedByName,
    DateTime UploadedAt);

public sealed record AuditLogDto(
    Guid Id,
    Guid? OrganizationId,
    Guid? FacilityId,
    string? FacilityName,
    Guid? UserId,
    string? UserEmail,
    string ActionType,
    string EntityType,
    string EntityId,
    string? PreviousValueJson,
    string? NewValueJson,
    string? MetadataJson,
    string? CorrelationId,
    string? IpAddress,
    DateTime OccurredAt);

// Analytics & Dashboard
public sealed record CategoryCountDto(string Category, int Count);
public sealed record RiskLevelCountDto(RiskLevel Level, int Count);
public sealed record MatrixCellDto(int Likelihood, int Severity, int Score, RiskLevel Level, int Count);

public sealed record FacilityComparisonDto(
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    FacilityType Type,
    int AssetCount,
    int OpenFindings,
    int CriticalFindings,
    int HighFindings,
    int ModerateFindings,
    int LowFindings,
    int OverdueActions,
    int CompletedActions,
    double AverageRiskScore,
    int InspectionsCount);

public sealed record MonthlyTrendPointDto(
    string Month,
    int FindingsIdentified,
    int HighOrCriticalIdentified,
    int ActionsCompleted,
    int InspectionsApproved,
    double AverageAssessmentScore);

public sealed record DashboardDto(
    int TotalFacilities,
    int TotalAssets,
    int TotalInspections,
    int PendingReviewInspections,
    int TotalOpenFindings,
    int CriticalFindings,
    int HighFindings,
    int OverdueActions,
    int CompletedActions,
    double AverageRiskScore,
    IReadOnlyList<RiskLevelCountDto> RiskDistribution,
    IReadOnlyList<MatrixCellDto> RiskMatrix,
    IReadOnlyList<FacilityComparisonDto> FacilityComparison,
    IReadOnlyList<CategoryCountDto> CategoryBreakdown,
    IReadOnlyList<MonthlyTrendPointDto> MonthlyTrends,
    IReadOnlyList<AuditLogDto> RecentActivities,
    IReadOnlyList<CorrectiveActionSummaryDto> UrgentOverdueActions,
    RiskScoringConfigDto ActiveScoringConfig,
    bool IsDemoData,
    int ActiveImpairmentsCount = 0);

public sealed record ReportMetadataDto(
    string ReportKey,
    string Title,
    string Description,
    string Format,
    bool RequiresFacilitySelection);
