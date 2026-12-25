using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Engine.Planning;

namespace Nuvora.UnitTests.Workflows.Engine;

public sealed class WorkflowOverlayProjectionTests
{
    [Fact]
    public void EveryDeclaredFixturePositionProjectsToDeclaredCanonicalStateWithoutThrowing()
    {
        var definition = new PlannerFixtures.Definition();
        OverlayDefinition?[] versions = [null, PlannerFixtures.Overlay(), PlannerFixtures.Overlay(version: 4) with { Slot = new("Confirmed", "Cancelled"), States = [PlannerFixtures.Stage("new-review")] }];
        string?[] codes = [null, "intake", "qualified", "ready", "new-review", "unknown"];
        var count = 0;
        foreach (var status in definition.CanonicalStates)
        {
            foreach (var code in codes)
            {
                foreach (var version in versions)
                {
                    var snapshot = PlannerFixtures.At(code) with { CanonicalStatus = status, PinnedVersion = version?.Version };
                    var projected = CanonicalProjection.Project(snapshot, version);
                    projected.Should().BeOneOf(definition.CanonicalStates);
                    projected.Should().Be(code is null || version is null ? status : version.Slot.From);
                    count++;
                }
            }
        }
        count.Should().Be(72);
    }

    [Fact]
    public void UnknownOverlayCodeUsesSuppliedPinnedSlotFrom() => CanonicalProjection.Project(PlannerFixtures.At("unknown") with { CanonicalStatus = "Cancelled" }, PlannerFixtures.Overlay()).Should().Be("Draft");

    [Fact]
    public void NoOverlayPositionUsesCanonicalStatusEvenWithSuppliedVersion() => CanonicalProjection.Project(PlannerFixtures.At(null) with { CanonicalStatus = "Confirmed" }, PlannerFixtures.Overlay()).Should().Be("Confirmed");
}
