using FluentValidation;
using RiskOps.Application.DTOs;
using RiskOps.Domain.Enums;

namespace RiskOps.Application.Validators;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one symbol.");
    }
}

public sealed class MfaVerifyCodeRequestValidator : AbstractValidator<MfaVerifyCodeRequest>
{
    public MfaVerifyCodeRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
    }
}

public sealed class MfaLoginVerifyRequestValidator : AbstractValidator<MfaLoginVerifyRequest>
{
    public MfaLoginVerifyRequestValidator()
    {
        RuleFor(x => x.MfaToken).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one symbol.");
    }
}

public sealed class UpdateOrganizationRequestValidator : AbstractValidator<UpdateOrganizationRequest>
{
    public UpdateOrganizationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Industry).NotEmpty().MaximumLength(120);
        RuleFor(x => x.HeadquartersLocation).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContactEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.ContactEmail)).MaximumLength(256);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.JobTitle).MaximumLength(120);
        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one symbol.");
        RuleFor(x => x.Roles).NotEmpty().Must(roles => roles.Count <= 10 && roles.All(r => RoleNames.All.Contains(r)))
            .WithMessage("Specify between 1 and 10 valid roles.");
        RuleFor(x => x.AssignedFacilityIds).Must(ids => ids == null || ids.Count <= 200)
            .WithMessage("Cannot assign more than 200 facilities in a single request.");
    }
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.JobTitle).MaximumLength(120);
        RuleFor(x => x.Roles).NotEmpty().Must(roles => roles.Count <= 10 && roles.All(r => RoleNames.All.Contains(r)))
            .WithMessage("Specify between 1 and 10 valid roles.");
        RuleFor(x => x.AssignedFacilityIds).Must(ids => ids == null || ids.Count <= 200)
            .WithMessage("Cannot assign more than 200 facilities in a single request.");
    }
}

public sealed class UpdateRiskScoringConfigRequestValidator : AbstractValidator<UpdateRiskScoringConfigRequest>
{
    public UpdateRiskScoringConfigRequestValidator()
    {
        RuleFor(x => x.LowMax).InclusiveBetween(1, 22);
        RuleFor(x => x.ModerateMax).GreaterThan(x => x.LowMax).LessThan(24);
        RuleFor(x => x.HighMax).GreaterThan(x => x.ModerateMax).LessThan(25);
        RuleFor(x => x.CriticalMin).Equal(x => x.HighMax + 1);
        RuleFor(x => x.CriticalSlaDays).InclusiveBetween(1, 365);
        RuleFor(x => x.HighSlaDays).GreaterThanOrEqualTo(x => x.CriticalSlaDays).LessThanOrEqualTo(365);
        RuleFor(x => x.ModerateSlaDays).GreaterThanOrEqualTo(x => x.HighSlaDays).LessThanOrEqualTo(365);
        RuleFor(x => x.LowSlaDays).GreaterThanOrEqualTo(x => x.ModerateSlaDays).LessThanOrEqualTo(365);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CreateFacilityRequestValidator : AbstractValidator<CreateFacilityRequest>
{
    public CreateFacilityRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.AddressLine).NotEmpty().MaximumLength(300);
        RuleFor(x => x.City).NotEmpty().MaximumLength(120);
        RuleFor(x => x.StateProvince).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Country).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PostalCode).NotEmpty().MaximumLength(24);
        RuleFor(x => x.FloorAreaSqMeters).GreaterThan(0).LessThanOrEqualTo(10_000_000);
        RuleFor(x => x.YearBuilt).InclusiveBetween(1850, 2100).When(x => x.YearBuilt.HasValue);
        RuleFor(x => x.OccupantCount).InclusiveBetween(0, 500_000).When(x => x.OccupantCount.HasValue);
        RuleFor(x => x.PrimaryOperations).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.ManagerUserIds).Must(ids => ids == null || ids.Count <= 200)
            .WithMessage("Cannot assign more than 200 managers in a single request.");
    }
}

public sealed class UpdateFacilityRequestValidator : AbstractValidator<UpdateFacilityRequest>
{
    public UpdateFacilityRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.AddressLine).NotEmpty().MaximumLength(300);
        RuleFor(x => x.City).NotEmpty().MaximumLength(120);
        RuleFor(x => x.StateProvince).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Country).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PostalCode).NotEmpty().MaximumLength(24);
        RuleFor(x => x.FloorAreaSqMeters).GreaterThan(0).LessThanOrEqualTo(10_000_000);
        RuleFor(x => x.YearBuilt).InclusiveBetween(1850, 2100).When(x => x.YearBuilt.HasValue);
        RuleFor(x => x.OccupantCount).InclusiveBetween(0, 500_000).When(x => x.OccupantCount.HasValue);
        RuleFor(x => x.PrimaryOperations).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.ManagerUserIds).Must(ids => ids == null || ids.Count <= 200)
            .WithMessage("Cannot assign more than 200 managers in a single request.");
    }
}

public sealed class CreateAssetRequestValidator : AbstractValidator<CreateAssetRequest>
{
    public CreateAssetRequestValidator()
    {
        RuleFor(x => x.FacilityId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Criticality).IsInEnum();
        RuleFor(x => x.Manufacturer).MaximumLength(120);
        RuleFor(x => x.Model).MaximumLength(120);
        RuleFor(x => x.SerialNumber).MaximumLength(120);
        RuleFor(x => x.LocationWithinFacility).MaximumLength(200);
        RuleFor(x => x.TechnicalNotes).MaximumLength(2000);
    }
}

public sealed class UpdateAssetRequestValidator : AbstractValidator<UpdateAssetRequest>
{
    public UpdateAssetRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Criticality).IsInEnum();
        RuleFor(x => x.Manufacturer).MaximumLength(120);
        RuleFor(x => x.Model).MaximumLength(120);
        RuleFor(x => x.SerialNumber).MaximumLength(120);
        RuleFor(x => x.LocationWithinFacility).MaximumLength(200);
        RuleFor(x => x.TechnicalNotes).MaximumLength(2000);
    }
}

public sealed class CreateMaintenanceRecordRequestValidator : AbstractValidator<CreateMaintenanceRecordRequest>
{
    public CreateMaintenanceRecordRequestValidator()
    {
        RuleFor(x => x.PerformedAt).NotEmpty();
        RuleFor(x => x.MaintenanceType).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Summary).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Outcome).IsInEnum();
        RuleFor(x => x.WorkOrderReference).MaximumLength(80);
    }
}

public sealed class CreateInspectionRequestValidator : AbstractValidator<CreateInspectionRequest>
{
    public CreateInspectionRequestValidator()
    {
        RuleFor(x => x.FacilityId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ScheduledDate).NotEmpty();
        RuleFor(x => x.ScopeSummary).MaximumLength(1500);
        RuleFor(x => x.AssetIds).Must(ids => ids == null || ids.Count <= 200)
            .WithMessage("Cannot link more than 200 assets in a single inspection request.");
        RuleFor(x => x.RecurrenceIntervalDays).InclusiveBetween(7, 365).When(x => x.RecurrenceIntervalDays.HasValue)
            .WithMessage("Recurrence interval must be between 7 and 365 days.");
    }
}

public sealed class UpdateInspectionRequestValidator : AbstractValidator<UpdateInspectionRequest>
{
    public UpdateInspectionRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ScheduledDate).NotEmpty();
        RuleFor(x => x.LeadInspectorId).NotEmpty();
        RuleFor(x => x.ScopeSummary).MaximumLength(1500);
        RuleFor(x => x.SummaryNotes).MaximumLength(4000);
        RuleFor(x => x.AssetIds).Must(ids => ids == null || ids.Count <= 200)
            .WithMessage("Cannot link more than 200 assets in a single inspection request.");
        RuleFor(x => x.RecurrenceIntervalDays).InclusiveBetween(7, 365).When(x => x.RecurrenceIntervalDays.HasValue)
            .WithMessage("Recurrence interval must be between 7 and 365 days.");
    }
}

public sealed class UpsertInspectionItemRequestValidator : AbstractValidator<UpsertInspectionItemRequest>
{
    public UpsertInspectionItemRequestValidator()
    {
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Prompt).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Response).IsInEnum();
        RuleFor(x => x.ObservationNotes).MaximumLength(2000);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 500);
    }
}

public sealed class CreateRiskFindingRequestValidator : AbstractValidator<CreateRiskFindingRequest>
{
    public CreateRiskFindingRequestValidator()
    {
        RuleFor(x => x.FacilityId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Likelihood).InclusiveBetween(1, 5);
        RuleFor(x => x.Severity).InclusiveBetween(1, 5);
        RuleFor(x => x.AssessmentRationale).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.EvidenceNotes).MaximumLength(2000);
        RuleFor(x => x.RecommendedAction).NotEmpty().MaximumLength(2000);
    }
}

public sealed class AssessRiskRequestValidator : AbstractValidator<AssessRiskRequest>
{
    public AssessRiskRequestValidator()
    {
        RuleFor(x => x.Likelihood).InclusiveBetween(1, 5);
        RuleFor(x => x.Severity).InclusiveBetween(1, 5);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Rationale).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.EvidenceNotes).MaximumLength(2000);
    }
}

public sealed class UpdateRiskFindingRequestValidator : AbstractValidator<UpdateRiskFindingRequest>
{
    public UpdateRiskFindingRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.RecommendedAction).NotEmpty().MaximumLength(2000);
    }
}

public sealed class CreateCorrectiveActionRequestValidator : AbstractValidator<CreateCorrectiveActionRequest>
{
    public CreateCorrectiveActionRequestValidator()
    {
        RuleFor(x => x.RiskFindingId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.DueDate).NotEmpty();
    }
}

public sealed class ProgressActionRequestValidator : AbstractValidator<ProgressActionRequest>
{
    public ProgressActionRequestValidator()
    {
        RuleFor(x => x.ProgressPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.Comment).MaximumLength(2000);
    }
}

public sealed class CompleteActionRequestValidator : AbstractValidator<CompleteActionRequest>
{
    public CompleteActionRequestValidator()
    {
        RuleFor(x => x.CompletionNotes).NotEmpty().MaximumLength(4000);
    }
}

public sealed class RejectActionRequestValidator : AbstractValidator<RejectActionRequest>
{
    public RejectActionRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(2000);
    }
}

public sealed class CancelActionRequestValidator : AbstractValidator<CancelActionRequest>
{
    public CancelActionRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(2000);
    }
}

public sealed class AddActionCommentRequestValidator : AbstractValidator<AddActionCommentRequest>
{
    public AddActionCommentRequestValidator()
    {
        RuleFor(x => x.Body).NotEmpty().MaximumLength(2000);
    }
}

public sealed class BroadcastAnnouncementRequestValidator : AbstractValidator<BroadcastAnnouncementRequest>
{
    public BroadcastAnnouncementRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Message).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Severity).IsInEnum();
        RuleFor(x => x.LinkUrl)
            .MaximumLength(300)
            .Must(url => string.IsNullOrWhiteSpace(url) || (url.StartsWith('/') && !url.StartsWith("//")))
            .WithMessage("LinkUrl must be a relative application path starting with '/'.");
    }
}

public sealed class UpsertInspectionTemplateRequestValidator : AbstractValidator<UpsertInspectionTemplateRequest>
{
    public UpsertInspectionTemplateRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.InspectionType).IsInEnum();
        RuleFor(x => x.Description).MaximumLength(600);
        RuleFor(x => x.Items)
            .NotEmpty().WithMessage("Template must contain at least one checklist item.")
            .Must(items => items.Count <= 100).WithMessage("Template cannot exceed 100 checklist items.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.Category).IsInEnum();
            item.RuleFor(i => i.Prompt).NotEmpty().MaximumLength(500);
            item.RuleFor(i => i.SortOrder).InclusiveBetween(0, 500);
        });
    }
}

public sealed class UpdateEscalationPolicyRequestValidator : AbstractValidator<UpdateEscalationPolicyRequest>
{
    public UpdateEscalationPolicyRequestValidator()
    {
        RuleFor(x => x.Tier1MaxDays).InclusiveBetween(1, 180);
        RuleFor(x => x.Tier2MaxDays).GreaterThan(x => x.Tier1MaxDays).LessThanOrEqualTo(365);
        RuleFor(x => x.ReminderLeadDays).InclusiveBetween(0, 30);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CreateImpairmentPermitRequestValidator : AbstractValidator<CreateImpairmentPermitRequest>
{
    public CreateImpairmentPermitRequestValidator()
    {
        RuleFor(x => x.FacilityId).NotEmpty();
        RuleFor(x => x.SystemAffected).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1500);
        RuleFor(x => x.FireWatchOwner).MaximumLength(120);
        RuleFor(x => x.Precautions).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.ScheduledStartAt).NotEmpty();
        RuleFor(x => x.ExpectedRestoreAt)
            .GreaterThan(x => x.ScheduledStartAt)
            .WithMessage("Expected restoration time must be later than scheduled start time.");
    }
}

public sealed class RestoreImpairmentRequestValidator : AbstractValidator<RestoreImpairmentRequest>
{
    public RestoreImpairmentRequestValidator()
    {
        RuleFor(x => x.RestorationNotes).NotEmpty().MaximumLength(1500);
    }
}

public sealed class CancelImpairmentRequestValidator : AbstractValidator<CancelImpairmentRequest>
{
    public CancelImpairmentRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}
