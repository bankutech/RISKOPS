using RiskOps.Domain.Common;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Workflows;

namespace RiskOps.Tests.Unit;

public sealed class WorkflowStateMachineTests
{
    [Fact]
    public void InspectionWorkflow_AllowsFullLifecycleAndRework()
    {
        Assert.True(InspectionWorkflow.CanTransition(InspectionStatus.Draft, InspectionStatus.InProgress));
        Assert.True(InspectionWorkflow.CanTransition(InspectionStatus.InProgress, InspectionStatus.Submitted));
        Assert.True(InspectionWorkflow.CanTransition(InspectionStatus.Submitted, InspectionStatus.UnderReview));
        Assert.True(InspectionWorkflow.CanTransition(InspectionStatus.UnderReview, InspectionStatus.InProgress));
        Assert.True(InspectionWorkflow.CanTransition(InspectionStatus.UnderReview, InspectionStatus.Approved));
    }

    [Theory]
    [InlineData(InspectionStatus.Draft, InspectionStatus.Approved)]
    [InlineData(InspectionStatus.Draft, InspectionStatus.Submitted)]
    [InlineData(InspectionStatus.InProgress, InspectionStatus.Approved)]
    [InlineData(InspectionStatus.Approved, InspectionStatus.InProgress)]
    [InlineData(InspectionStatus.Submitted, InspectionStatus.Draft)]
    public void InspectionWorkflow_BlocksIllegalTransitions(InspectionStatus from, InspectionStatus to)
    {
        Assert.Throws<ConflictException>(() => InspectionWorkflow.EnsureTransition(from, to));
    }

    [Fact]
    public void CorrectiveActionWorkflow_AllowsHappyPathReopenAndCancel()
    {
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.Open, CorrectiveActionStatus.Assigned));
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.Assigned, CorrectiveActionStatus.InProgress));
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.InProgress, CorrectiveActionStatus.PendingVerification));
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.PendingVerification, CorrectiveActionStatus.Completed));
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.PendingVerification, CorrectiveActionStatus.Reopened));
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.Reopened, CorrectiveActionStatus.InProgress));
        Assert.True(CorrectiveActionWorkflow.CanTransition(CorrectiveActionStatus.Open, CorrectiveActionStatus.Cancelled));
    }

    [Theory]
    [InlineData(CorrectiveActionStatus.Open, CorrectiveActionStatus.Completed)]
    [InlineData(CorrectiveActionStatus.Open, CorrectiveActionStatus.PendingVerification)]
    [InlineData(CorrectiveActionStatus.Assigned, CorrectiveActionStatus.Completed)]
    [InlineData(CorrectiveActionStatus.Cancelled, CorrectiveActionStatus.InProgress)]
    [InlineData(CorrectiveActionStatus.Cancelled, CorrectiveActionStatus.Open)]
    public void CorrectiveActionWorkflow_BlocksIllegalTransitions(CorrectiveActionStatus from, CorrectiveActionStatus to)
    {
        Assert.Throws<ConflictException>(() => CorrectiveActionWorkflow.EnsureTransition(from, to));
    }

    [Theory]
    [InlineData(CorrectiveActionStatus.InProgress, 5, false, 0)]
    [InlineData(CorrectiveActionStatus.InProgress, -1, true, 1)]
    [InlineData(CorrectiveActionStatus.Assigned, -7, true, 1)]
    [InlineData(CorrectiveActionStatus.InProgress, -8, true, 2)]
    [InlineData(CorrectiveActionStatus.Reopened, -14, true, 2)]
    [InlineData(CorrectiveActionStatus.InProgress, -15, true, 3)]
    [InlineData(CorrectiveActionStatus.Completed, -30, false, 0)]
    [InlineData(CorrectiveActionStatus.Cancelled, -30, false, 0)]
    public void OverdueAndEscalationTier_ComputeExpectedValues(
        CorrectiveActionStatus status, int dueOffsetDays, bool expectedOverdue, int expectedTier)
    {
        var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        var due = now.AddDays(dueOffsetDays);

        Assert.Equal(expectedOverdue, CorrectiveActionWorkflow.IsOverdue(status, due, now));
        Assert.Equal(expectedTier, CorrectiveActionWorkflow.CalculateEscalationLevel(status, due, now));
    }

    [Theory]
    [InlineData(-2, 3, 10, 1)]
    [InlineData(-3, 3, 10, 1)]
    [InlineData(-4, 3, 10, 2)]
    [InlineData(-10, 3, 10, 2)]
    [InlineData(-11, 3, 10, 3)]
    public void CustomEscalationPolicyThresholds_ComputeExpectedTier(int dueOffsetDays, int tier1Max, int tier2Max, int expectedTier)
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var tier = CorrectiveActionWorkflow.CalculateEscalationLevel(
            CorrectiveActionStatus.InProgress, now.AddDays(dueOffsetDays), now, tier1Max, tier2Max);
        Assert.Equal(expectedTier, tier);
    }

    [Fact]
    public void EnsureEscalationPolicyValid_RejectsInvertedOrOutOfRangeThresholds()
    {
        CorrectiveActionWorkflow.EnsureEscalationPolicyValid(5, 14, 3);
        Assert.Throws<ValidationDomainException>(() => CorrectiveActionWorkflow.EnsureEscalationPolicyValid(0, 14, 3));
        Assert.Throws<ValidationDomainException>(() => CorrectiveActionWorkflow.EnsureEscalationPolicyValid(14, 14, 3));
        Assert.Throws<ValidationDomainException>(() => CorrectiveActionWorkflow.EnsureEscalationPolicyValid(5, 400, 3));
        Assert.Throws<ValidationDomainException>(() => CorrectiveActionWorkflow.EnsureEscalationPolicyValid(5, 14, 31));
    }

    [Fact]
    public void EnsurePrerequisiteCompleted_BlocksIncompleteAndAllowsCompleted()
    {
        CorrectiveActionWorkflow.EnsurePrerequisiteCompleted(null, null);
        CorrectiveActionWorkflow.EnsurePrerequisiteCompleted("ACT-2026-0001", CorrectiveActionStatus.Completed);

        var ex = Assert.Throws<ConflictException>(() =>
            CorrectiveActionWorkflow.EnsurePrerequisiteCompleted("ACT-2026-0001", CorrectiveActionStatus.InProgress));
        Assert.Equal("prerequisite_action_incomplete", ex.Code);
    }

    [Fact]
    public void CalculateNextScheduledDate_EnforcesBoundsAndAddsInterval()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc),
            CorrectiveActionWorkflow.CalculateNextScheduledDate(start, 90));
        Assert.Throws<ValidationDomainException>(() => CorrectiveActionWorkflow.CalculateNextScheduledDate(start, 6));
        Assert.Throws<ValidationDomainException>(() => CorrectiveActionWorkflow.CalculateNextScheduledDate(start, 366));
    }

    [Fact]
    public void ImpairmentWorkflow_AllowsValidLifecycleAndBlocksIllegalTransitions()
    {
        Assert.True(ImpairmentWorkflow.CanTransition(ImpairmentStatus.Scheduled, ImpairmentStatus.Active));
        Assert.True(ImpairmentWorkflow.CanTransition(ImpairmentStatus.Scheduled, ImpairmentStatus.Cancelled));
        Assert.True(ImpairmentWorkflow.CanTransition(ImpairmentStatus.Active, ImpairmentStatus.Restored));
        Assert.True(ImpairmentWorkflow.CanTransition(ImpairmentStatus.Active, ImpairmentStatus.Cancelled));

        Assert.Throws<ConflictException>(() => ImpairmentWorkflow.EnsureTransition(ImpairmentStatus.Scheduled, ImpairmentStatus.Restored));
        Assert.Throws<ConflictException>(() => ImpairmentWorkflow.EnsureTransition(ImpairmentStatus.Restored, ImpairmentStatus.Active));
        Assert.Throws<ConflictException>(() => ImpairmentWorkflow.EnsureTransition(ImpairmentStatus.Cancelled, ImpairmentStatus.Active));
    }

    [Theory]
    [InlineData(ImpairmentStatus.Active, -1, true)]
    [InlineData(ImpairmentStatus.Active, 1, false)]
    [InlineData(ImpairmentStatus.Scheduled, -1, false)]
    [InlineData(ImpairmentStatus.Restored, -10, false)]
    [InlineData(ImpairmentStatus.Cancelled, -10, false)]
    public void ImpairmentWorkflow_IsOverdue_OnlyFlagsPastDueActivePermits(
        ImpairmentStatus status, int offsetHours, bool expectedOverdue)
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expectedOverdue, ImpairmentWorkflow.IsOverdue(status, now.AddHours(offsetHours), now));
    }
}
