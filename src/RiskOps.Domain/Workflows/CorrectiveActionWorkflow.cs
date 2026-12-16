using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Workflows;

/// <summary>
/// Server-authoritative state machine for Corrective Actions (CAPA) and overdue escalation logic.
/// Primary flow: Open -> Assigned -> InProgress -> PendingVerification -> Completed
/// Also supports Reopened (rejected verification or regression) and Cancelled (with justification).
/// </summary>
public static class CorrectiveActionWorkflow
{
    private static readonly IReadOnlyDictionary<CorrectiveActionStatus, CorrectiveActionStatus[]> AllowedTransitions =
        new Dictionary<CorrectiveActionStatus, CorrectiveActionStatus[]>
        {
            [CorrectiveActionStatus.Open] =
            [
                CorrectiveActionStatus.Assigned,
                CorrectiveActionStatus.Cancelled
            ],
            [CorrectiveActionStatus.Assigned] =
            [
                CorrectiveActionStatus.Assigned, // reassignment
                CorrectiveActionStatus.InProgress,
                CorrectiveActionStatus.Cancelled
            ],
            [CorrectiveActionStatus.InProgress] =
            [
                CorrectiveActionStatus.Assigned, // reassignment before completion
                CorrectiveActionStatus.PendingVerification,
                CorrectiveActionStatus.Cancelled
            ],
            [CorrectiveActionStatus.PendingVerification] =
            [
                CorrectiveActionStatus.Completed,
                CorrectiveActionStatus.Reopened
            ],
            [CorrectiveActionStatus.Reopened] =
            [
                CorrectiveActionStatus.Assigned,
                CorrectiveActionStatus.InProgress,
                CorrectiveActionStatus.Cancelled
            ],
            [CorrectiveActionStatus.Completed] =
            [
                CorrectiveActionStatus.Reopened
            ],
            [CorrectiveActionStatus.Cancelled] = []
        };

    public static bool CanTransition(CorrectiveActionStatus from, CorrectiveActionStatus to) =>
        AllowedTransitions.TryGetValue(from, out var targets) && targets.Contains(to);

    public static CorrectiveActionStatus[] GetAllowedNextStates(CorrectiveActionStatus current) =>
        AllowedTransitions.TryGetValue(current, out var targets) ? targets : [];

    public static void EnsureTransition(CorrectiveActionStatus from, CorrectiveActionStatus to)
    {
        if (!CanTransition(from, to))
        {
            throw new ConflictException(
                $"Corrective action cannot transition from '{from}' to '{to}'.",
                "invalid_action_transition");
        }
    }

    public static bool IsTerminal(CorrectiveActionStatus status) =>
        status is CorrectiveActionStatus.Completed or CorrectiveActionStatus.Cancelled;

    public static bool IsOverdue(CorrectiveActionStatus status, DateTime dueDateUtc, DateTime asOfUtc) =>
        !IsTerminal(status) && dueDateUtc < asOfUtc;

    /// <summary>
    /// Tier 0: not overdue
    /// Tier 1: 1–tier1MaxDays overdue (Facility Manager reminder)
    /// Tier 2: (tier1MaxDays+1)–tier2MaxDays overdue (Risk Engineer escalation)
    /// Tier 3: >tier2MaxDays overdue (Executive management escalation)
    /// </summary>
    public static int CalculateEscalationLevel(
        CorrectiveActionStatus status,
        DateTime dueDateUtc,
        DateTime asOfUtc,
        int tier1MaxDays = 7,
        int tier2MaxDays = 14)
    {
        if (!IsOverdue(status, dueDateUtc, asOfUtc))
            return 0;

        var t1 = Math.Max(1, tier1MaxDays);
        var t2 = Math.Max(t1 + 1, tier2MaxDays);
        var daysOverdue = (asOfUtc - dueDateUtc).TotalDays;
        if (daysOverdue <= t1) return 1;
        if (daysOverdue <= t2) return 2;
        return 3;
    }

    public static void EnsureEscalationPolicyValid(int tier1MaxDays, int tier2MaxDays, int reminderLeadDays)
    {
        var errors = new Dictionary<string, string[]>();
        if (tier1MaxDays is < 1 or > 180)
            errors["tier1MaxDays"] = ["Tier 1 escalation threshold must be between 1 and 180 days."];
        if (tier2MaxDays <= tier1MaxDays || tier2MaxDays > 365)
            errors["tier2MaxDays"] = ["Tier 2 escalation threshold must be greater than Tier 1 and at most 365 days."];
        if (reminderLeadDays is < 0 or > 30)
            errors["reminderLeadDays"] = ["Reminder lead window must be between 0 and 30 days."];
        if (errors.Count > 0)
            throw new ValidationDomainException("Invalid escalation policy thresholds.", errors);
    }

    public static void EnsurePrerequisiteCompleted(string? prerequisiteActionCode, CorrectiveActionStatus? prerequisiteStatus)
    {
        if (prerequisiteStatus.HasValue && prerequisiteStatus.Value != CorrectiveActionStatus.Completed)
        {
            var codeLabel = string.IsNullOrWhiteSpace(prerequisiteActionCode) ? "prerequisite action" : prerequisiteActionCode;
            throw new ConflictException(
                $"Cannot verify completion until prerequisite action '{codeLabel}' is Completed (currently '{prerequisiteStatus.Value}').",
                "prerequisite_action_incomplete");
        }
    }

    public static DateTime CalculateNextScheduledDate(DateTime scheduledDateUtc, int recurrenceIntervalDays)
    {
        if (recurrenceIntervalDays is < 7 or > 365)
        {
            throw new ValidationDomainException(
                "Recurrence interval must be between 7 and 365 days.",
                new Dictionary<string, string[]> { ["recurrenceIntervalDays"] = ["Must be between 7 and 365 days."] });
        }
        return scheduledDateUtc.AddDays(recurrenceIntervalDays);
    }
}
