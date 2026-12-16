using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Entities;

public class CorrectiveAction : TenantAuditableEntity
{
    public string ActionCode { get; set; } = string.Empty;
    public Guid FacilityId { get; set; }
    public Guid RiskFindingId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ActionPriority Priority { get; set; }
    public CorrectiveActionStatus Status { get; set; } = CorrectiveActionStatus.Open;
    public Guid? AssignedToUserId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public Guid? VerifiedByUserId { get; set; }
    public DateTime DueDate { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? SubmittedForVerificationAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public int ProgressPercent { get; set; }
    public string? CompletionNotes { get; set; }
    public string? VerificationNotes { get; set; }
    public string? RejectionReason { get; set; }
    public string? CancellationReason { get; set; }
    public bool IsOverdue { get; set; }
    public int EscalationLevel { get; set; }
    public DateTime? LastEscalatedAt { get; set; }
    public Guid? DependsOnActionId { get; set; }

    public Facility Facility { get; set; } = null!;
    public RiskFinding RiskFinding { get; set; } = null!;
    public CorrectiveAction? DependsOnAction { get; set; }
    public ICollection<ActionComment> Comments { get; set; } = new List<ActionComment>();
    public ICollection<ActionHistory> History { get; set; } = new List<ActionHistory>();
}

public class ActionComment : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid CorrectiveActionId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string Body { get; set; } = string.Empty;
    public bool IsTechnicalNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public CorrectiveAction CorrectiveAction { get; set; } = null!;
}

/// <summary>
/// Append-only lifecycle transition log for corrective actions.
/// </summary>
public class ActionHistory : BaseEntity, ITenantEntity, IAppendOnly
{
    public Guid OrganizationId { get; set; }
    public Guid CorrectiveActionId { get; set; }
    public CorrectiveActionStatus? FromStatus { get; set; }
    public CorrectiveActionStatus ToStatus { get; set; }
    public Guid ChangedByUserId { get; set; }
    public string? Comment { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    public CorrectiveAction CorrectiveAction { get; set; } = null!;
}
