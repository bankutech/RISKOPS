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
}
