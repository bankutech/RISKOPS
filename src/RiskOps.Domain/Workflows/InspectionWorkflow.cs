using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Workflows;

/// <summary>
/// Server-authoritative state machine for the Inspection lifecycle:
/// Draft -> InProgress -> Submitted -> UnderReview -> Approved
/// (UnderReview -> InProgress allowed when reviewer returns inspection for rework with review notes.)
/// </summary>
public static class InspectionWorkflow
{
    private static readonly IReadOnlyDictionary<InspectionStatus, InspectionStatus[]> AllowedTransitions =
        new Dictionary<InspectionStatus, InspectionStatus[]>
        {
            [InspectionStatus.Draft] = [InspectionStatus.InProgress],
            [InspectionStatus.InProgress] = [InspectionStatus.Submitted],
            [InspectionStatus.Submitted] = [InspectionStatus.UnderReview],
            [InspectionStatus.UnderReview] = [InspectionStatus.Approved, InspectionStatus.InProgress],
            [InspectionStatus.Approved] = []
        };

    public static bool CanTransition(InspectionStatus from, InspectionStatus to) =>
        AllowedTransitions.TryGetValue(from, out var targets) && targets.Contains(to);

    public static InspectionStatus[] GetAllowedNextStates(InspectionStatus current) =>
        AllowedTransitions.TryGetValue(current, out var targets) ? targets : [];

    public static void EnsureTransition(InspectionStatus from, InspectionStatus to)
    {
        if (!CanTransition(from, to))
        {
            throw new ConflictException(
                $"Inspection cannot transition from '{from}' to '{to}'.",
                "invalid_inspection_transition");
        }
    }

    public static bool CanEditDetails(InspectionStatus status) =>
        status is InspectionStatus.Draft or InspectionStatus.InProgress;
}
