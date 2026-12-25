using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Contracts.Runtime;
using Nuvora.Workflows.Engine.Planning;

namespace Nuvora.UnitTests.Workflows.Engine;

public sealed class WorkflowOverlayVersionPinningTests
{
    [Fact]
    public void InFlightVersionThreeWinsOverObservablyDifferentActiveVersionFour()
    {
        var pinned = PlannerFixtures.Overlay();
        var active = ActiveFour();
        var plan = OverlayPlanner.Plan(new PlannerFixtures.Definition(), active, pinned, PlannerFixtures.At("intake"), PlannerFixtures.Move("qualified"));
        var move = plan.Should().BeOfType<MoveOverlay>().Which;
        move.WorkflowVersion.Should().Be(3);
        move.OverlayCode.Should().Be("qualified");
        active.States.Should().NotContain(state => state.Code == move.OverlayCode);
    }

    [Fact]
    public void NewEntrantUsesActiveVersionFour()
    {
        var plan = OverlayPlanner.Plan(new PlannerFixtures.Definition(), ActiveFour(), PlannerFixtures.Overlay(), PlannerFixtures.At(null), PlannerFixtures.Advance());
        var enter = plan.Should().BeOfType<EnterOverlay>().Which;
        enter.OverlayCode.Should().Be("new-intake");
        enter.WorkflowVersion.Should().Be(4);
    }

    [Fact]
    public void MissingPinnedDefinitionNeverFallsBackToActive() => Refused(null, PlannerFixtures.At("intake"));

    [Fact]
    public void MismatchedPinnedDefinitionNeverFallsBackToActive() => Refused(PlannerFixtures.Overlay(version: 4), PlannerFixtures.At("intake"));

    [Fact]
    public void MissingPinnedNumberNeverGuesses() => Refused(PlannerFixtures.Overlay(), PlannerFixtures.At("intake") with { PinnedVersion = null });

    [Fact]
    public void InvalidUnusedActiveDoesNotBlockValidPinnedContinuation()
    {
        var active = ActiveFour() with { MovementPolicy = MovementPolicy.None, States = [PlannerFixtures.Stage("bad") with { Kind = OverlayStateKind.None }] };
        OverlayPlanner.Plan(new PlannerFixtures.Definition(), active, PlannerFixtures.Overlay(), PlannerFixtures.At("intake"), PlannerFixtures.Move("qualified")).Should().BeOfType<MoveOverlay>();
    }

    [Fact]
    public void IrrelevantPinnedInputDoesNotBlockActiveEntry() => OverlayPlanner.Plan(new PlannerFixtures.Definition(), ActiveFour(), PlannerFixtures.Overlay() with { States = [] }, PlannerFixtures.At(null), PlannerFixtures.Advance()).Should().BeOfType<EnterOverlay>();

    private static OverlayDefinition ActiveFour() => PlannerFixtures.Overlay(MovementPolicy.Free, 4) with { States = [PlannerFixtures.Stage("new-intake"), PlannerFixtures.Stage("new-ready")] };
    private static void Refused(OverlayDefinition? pinned, OverlayParticipantSnapshot participant) => OverlayPlannerTests.Refusal(OverlayPlanner.Plan(new PlannerFixtures.Definition(), ActiveFour(), pinned, participant, PlannerFixtures.Move("qualified")), "workflow.advance.pinned_version_missing");
}
