using RiskOps.Domain.Enums;

namespace RiskOps.Application.DTOs;

public sealed record LoginRequest(string Email, string Password);

public sealed record AuthUserDto(
    Guid Id,
    Guid OrganizationId,
    string OrganizationName,
    bool IsDemoOrganization,
    string Email,
    string FullName,
    string? JobTitle,
    IReadOnlyList<string> Roles,
    IReadOnlyList<Guid> AssignedFacilityIds,
    bool TwoFactorEnabled = false);

public sealed record AuthResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    AuthUserDto? User,
    bool RequiresMfa = false,
    string? MfaToken = null);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record MfaSetupResponse(string SharedKey, string AuthenticatorUri);

public sealed record MfaVerifyCodeRequest(string Code);

public sealed record MfaDisableRequest(string? Password, string? Code);

public sealed record MfaLoginVerifyRequest(string MfaToken, string Code);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);

public sealed record OrganizationDto(
    Guid Id,
    string Code,
    string Name,
    string Industry,
    string HeadquartersLocation,
    string? ContactEmail,
    string? Description,
    bool IsDemoData,
    bool IsActive,
    DateTime CreatedAt);

public sealed record UpdateOrganizationRequest(
    string Name,
    string Industry,
    string HeadquartersLocation,
    string? ContactEmail,
    string? Description);

public sealed record UserDto(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string FullName,
    string? JobTitle,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<Guid> AssignedFacilityIds,
    DateTime CreatedAt);

public sealed record AssignableUserDto(
    Guid Id,
    string FullName,
    string? JobTitle,
    IReadOnlyList<string> Roles);

public sealed record CreateUserRequest(
    string Email,
    string FullName,
    string? JobTitle,
    string Password,
    IReadOnlyList<string> Roles,
    IReadOnlyList<Guid>? AssignedFacilityIds);

public sealed record UpdateUserRequest(
    string FullName,
    string? JobTitle,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<Guid>? AssignedFacilityIds);

public sealed record RiskScoringConfigDto(
    Guid Id,
    int Version,
    int LowMax,
    int ModerateMax,
    int HighMax,
    int CriticalMin,
    int LowSlaDays,
    int ModerateSlaDays,
    int HighSlaDays,
    int CriticalSlaDays,
    bool IsActive,
    string? Notes,
    string? CreatedByName,
    DateTime CreatedAt);

public sealed record UpdateRiskScoringConfigRequest(
    int LowMax,
    int ModerateMax,
    int HighMax,
    int CriticalMin,
    int LowSlaDays,
    int ModerateSlaDays,
    int HighSlaDays,
    int CriticalSlaDays,
    string? Notes);

public sealed record FacilityManagerSummaryDto(Guid UserId, string FullName, string Email, DateTime AssignedAt);

public sealed record FacilityDto(
    Guid Id,
    string Code,
    string Name,
    FacilityType Type,
    FacilityStatus Status,
    string AddressLine,
    string City,
    string StateProvince,
    string Country,
    string PostalCode,
    decimal FloorAreaSqMeters,
    int? YearBuilt,
    int? OccupantCount,
    string? PrimaryOperations,
    string? Notes,
    int AssetCount,
    int OpenFindingsCount,
    int CriticalFindingsCount,
    int OverdueActionsCount,
    int TotalInspectionsCount,
    IReadOnlyList<FacilityManagerSummaryDto> Managers,
    string RowVersion,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record FacilityOptionDto(Guid Id, string Code, string Name, FacilityType Type, FacilityStatus Status);

public sealed record CreateFacilityRequest(
    string Name,
    FacilityType Type,
    FacilityStatus Status,
    string AddressLine,
    string City,
    string StateProvince,
    string Country,
    string PostalCode,
    decimal FloorAreaSqMeters,
    int? YearBuilt,
    int? OccupantCount,
    string? PrimaryOperations,
    string? Notes,
    IReadOnlyList<Guid>? ManagerUserIds);

public sealed record UpdateFacilityRequest(
    string Name,
    FacilityType Type,
    FacilityStatus Status,
    string AddressLine,
    string City,
    string StateProvince,
    string Country,
    string PostalCode,
    decimal FloorAreaSqMeters,
    int? YearBuilt,
    int? OccupantCount,
    string? PrimaryOperations,
    string? Notes,
    IReadOnlyList<Guid>? ManagerUserIds,
    string? RowVersion);

public sealed record FacilityOverviewDto(
    FacilityDto Facility,
    IReadOnlyList<CategoryCountDto> AssetsByCategory,
    IReadOnlyList<RiskLevelCountDto> FindingsByLevel,
    IReadOnlyList<AuditLogDto> RecentActivity);

public sealed record AssetDto(
    Guid Id,
    Guid FacilityId,
    string FacilityCode,
    string FacilityName,
    string AssetTag,
    string Name,
    AssetCategory Category,
    AssetStatus Status,
    AssetCriticality Criticality,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    string? LocationWithinFacility,
    DateTime? InstalledAt,
    DateTime? LastMaintenanceAt,
    DateTime? NextMaintenanceAt,
    string? TechnicalNotes,
    int OpenFindingsCount,
    string RowVersion,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record AssetMaintenanceRecordDto(
    Guid Id,
    Guid AssetId,
    Guid PerformedByUserId,
    string PerformedByName,
    DateTime PerformedAt,
    string MaintenanceType,
    string Summary,
    MaintenanceOutcome Outcome,
    DateTime? NextDueAt,
    string? WorkOrderReference,
    DateTime CreatedAt);

public sealed record CreateAssetRequest(
    Guid FacilityId,
    string Name,
    AssetCategory Category,
    AssetStatus Status,
    AssetCriticality Criticality,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    string? LocationWithinFacility,
    DateTime? InstalledAt,
    DateTime? NextMaintenanceAt,
    string? TechnicalNotes);

public sealed record UpdateAssetRequest(
    string Name,
    AssetCategory Category,
    AssetStatus Status,
    AssetCriticality Criticality,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    string? LocationWithinFacility,
    DateTime? InstalledAt,
    DateTime? NextMaintenanceAt,
    string? TechnicalNotes,
    string? RowVersion);

public sealed record CreateMaintenanceRecordRequest(
    DateTime PerformedAt,
    string MaintenanceType,
    string Summary,
    MaintenanceOutcome Outcome,
    DateTime? NextDueAt,
    string? WorkOrderReference);

public sealed record AssetDetailDto(
    AssetDto Asset,
    IReadOnlyList<AssetMaintenanceRecordDto> MaintenanceHistory,
    IReadOnlyList<InspectionSummaryDto> InspectionHistory,
    IReadOnlyList<RiskFindingSummaryDto> RiskFindings);
