using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Workflows;

/// <summary>
/// Server-authoritative state machine for Fire-Protection Impairment (Red-Tag) permits.
/// Flow: Scheduled -> Active -> Restored (or Cancelled prior to restoration).
/// </summary>
public static class ImpairmentWorkflow
{
    private static readonly IReadOnlyDictionary<ImpairmentStatus, ImpairmentStatus[]> AllowedTransitions =
        new Dictionary<ImpairmentStatus, ImpairmentStatus[]>
        {
            [ImpairmentStatus.Scheduled] = [ImpairmentStatus.Active, ImpairmentStatus.Cancelled],
            [ImpairmentStatus.Active] = [ImpairmentStatus.Restored, ImpairmentStatus.Cancelled],
            [ImpairmentStatus.Restored] = [],
            [ImpairmentStatus.Cancelled] = []
        };

    public static bool CanTransition(ImpairmentStatus from, ImpairmentStatus to) =>
        AllowedTransitions.TryGetValue(from, out var targets) && targets.Contains(to);

    public static ImpairmentStatus[] GetAllowedNextStates(ImpairmentStatus current) =>
        AllowedTransitions.TryGetValue(current, out var targets) ? targets : [];

    public static void EnsureTransition(ImpairmentStatus from, ImpairmentStatus to)
    {
        if (!CanTransition(from, to))
        {
            throw new ConflictException(
                $"Impairment permit cannot transition from '{from}' to '{to}'.",
                "invalid_impairment_transition");
        }
    }

    public static bool IsOverdue(ImpairmentStatus status, DateTime expectedRestoreAtUtc, DateTime asOfUtc) =>
        status == ImpairmentStatus.Active && expectedRestoreAtUtc < asOfUtc;
}
