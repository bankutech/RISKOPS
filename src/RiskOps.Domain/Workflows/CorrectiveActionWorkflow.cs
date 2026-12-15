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
    /// Tier 1: 1–7 days overdue (Facility Manager reminder)
    /// Tier 2: 8–14 days overdue (Risk Engineer escalation)
    /// Tier 3: >14 days overdue (Executive management escalation)
    /// </summary>
    public static int CalculateEscalationLevel(CorrectiveActionStatus status, DateTime dueDateUtc, DateTime asOfUtc)
    {
        if (!IsOverdue(status, dueDateUtc, asOfUtc))
            return 0;

        var daysOverdue = (asOfUtc - dueDateUtc).TotalDays;
        if (daysOverdue <= 7) return 1;
        if (daysOverdue <= 14) return 2;
        return 3;
    }
}
