using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Contracts.Runtime;
using Nuvora.Workflows.Engine.Planning;

namespace Nuvora.UnitTests.Workflows.Engine;

public sealed class OverlayRejectionPlanningTests
{
    [Fact]
    public void RejectWithoutAnEarlierStageReturnsToTheUnchangedCanonicalState()
    {
        var overlay = PlannerFixtures.WithApprovals() with
        {
            States = [PlannerFixtures.Approval("manager-approval"), PlannerFixtures.Approval("cfo-approval")],
        };
        var plan = Reject(overlay, "manager-approval");
        plan.Should().BeOfType<ReturnToCanonical>().Which.Slot.Should().Be(PlannerFixtures.Slot);
    }

    [Fact]
    public void RejectFromAnApprovalReturnsToTheNearestEarlierStage()
    {
        var plan = Reject(PlannerFixtures.WithApprovals(), "cfo-approval");
        var move = plan.Should().BeOfType<MoveOverlay>().Which;
        move.OverlayCode.Should().Be("ready");
        move.Slot.Should().Be(PlannerFixtures.Slot);
    }

    [Fact]
    public void RejectFromAStageRequiresAnApprovalPosition()
    {
        Reject(PlannerFixtures.WithApprovals(), "ready").Should().BeOfType<Refused>()
            .Which.Code.Should().Be("workflow.advance.approval_required");
    }

    [Theory]
    [InlineData(AdvanceOrigin.System, null, null)]
    [InlineData(AdvanceOrigin.Operator, "Confirmed", null)]
    [InlineData(AdvanceOrigin.Operator, null, "ready")]
    public void RejectRefusesSystemOriginAndExplicitTargets(AdvanceOrigin origin, string? canonical, string? target)
    {
        var overlay = PlannerFixtures.WithApprovals();
        OverlayPlanner.Plan(new PlannerFixtures.Definition(), null, overlay,
            PlannerFixtures.At("manager-approval"), new(AdvanceAction.Reject, origin, canonical, target))
            .Should().BeOfType<Refused>().Which.Code.Should().Be("workflow.advance.request_invalid");
    }

    private static AdvancePlan Reject(OverlayDefinition overlay, string current) =>
        OverlayPlanner.Plan(new PlannerFixtures.Definition(), null, overlay, PlannerFixtures.At(current),
            new(AdvanceAction.Reject, AdvanceOrigin.Operator));
}
