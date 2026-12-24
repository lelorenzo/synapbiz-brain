using FluentAssertions;
using Moq;
using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Engine.Registry;

namespace Nuvora.UnitTests.Workflows.Engine;

/// <summary>Boot refusals, freezing and D-23 enum fidelity for the pure registry.</summary>
public sealed class WorkflowCanonicalRegistryTests
{
    [Fact]
    public void DuplicateModuleAndAggregateAreRefusedAtFreeze()
    {
        var registry = new WorkflowCanonicalRegistry(["fixture", "other"]);
        registry.Register(new Definition(), typeof(FixtureState));
        registry.Register(new Definition(), typeof(FixtureState));
        ShouldRefuse(registry, "workflow.definition.duplicate");
    }

    [Theory]
    [InlineData("Unknown", "Approved")]
    [InlineData("Draft", "Unknown")]
    public void TransitionNamingAnUnknownStateIsRefused(string from, string to)
    {
        var registry = Registered(new Definition { Transitions = [new(from, to)], OverlayInsertionPoints = [] });
        ShouldRefuse(registry, "workflow.definition.unknown_state");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DuplicateSlotPairsAreTyped422Refusals(bool duplicateTransition)
    {
        var slot = new CanonicalSlot("Draft", "Approved");
        var definition = duplicateTransition
            ? new Definition { Transitions = [slot, new("Draft", "Approved")] }
            : new Definition { OverlayInsertionPoints = [new(slot), new(new("Draft", "Approved"))] };
        var registry = Registered(definition);
        var error = FluentActions.Invoking(registry.Freeze).Should().Throw<WorkflowDefinitionException>().Which;
        error.ErrorCode.Should().Be("workflow.definition.duplicate");
        error.StatusCode.Should().Be(422);
    }

    [Fact]
    public void InsertionPointThatIsNotADeclaredTransitionIsRefused()
    {
        var registry = Registered(new Definition { OverlayInsertionPoints = [new(new("Approved", "Draft"))] });
        ShouldRefuse(registry, "workflow.definition.slot_not_a_transition");
    }

    [Fact]
    public void InsertionPointThatIsAlsoBlockedIsRefused()
    {
        var registry = Registered(new Definition { OverlayInjectionBlocked = new HashSet<CanonicalSlot> { new("Draft", "Approved") } });
        ShouldRefuse(registry, "workflow.definition.slot_blocked_and_open");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Pipeline")]
    [InlineData("pipeline_key")]
    [InlineData("pipeline\n")]
    [InlineData("-pipeline")]
    [InlineData("pipeline-")]
    [InlineData("pipe--line")]
    public void VariantDimensionThatIsNotKebabCaseIsRefused(string variant)
    {
        ShouldRefuse(Registered(new Definition { VariantDimension = variant }), "workflow.definition.variant_invalid");
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(0, null)]
    [InlineData(1, " ")]
    [InlineData(1, null)]
    [InlineData(2, "")]
    [InlineData(2, null)]
    [InlineData(3, " ")]
    [InlineData(3, null)]
    public void EachMissingPermissionIsRefused(int index, string? missing)
    {
        var values = new[] { "fixture.workflow.read", "fixture.workflow.author", "fixture.workflow.approve", "fixture.workflow.branch-author" };
        values[index] = missing!;
        var permissions = new WorkflowPermissions(values[0], values[1], values[2], values[3]);
        ShouldRefuse(Registered(new Definition { Permissions = permissions }), "workflow.definition.permissions_missing");
    }

    [Fact]
    public void MissingPermissionDescriptorIsRefused()
    {
        ShouldRefuse(Registered(new Definition { Permissions = null! }), "workflow.definition.permissions_missing");
    }

    [Fact]
    public void RegisteringAfterFreezeThrows()
    {
        var registry = Registered(new Definition());
        registry.Freeze();
        FluentActions.Invoking(() => registry.Register(new Definition { AggregateType = "another" }, typeof(FixtureState)))
            .Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("pipeline")]
    [InlineData("pipeline-2")]
    public void ValidDefinitionsFreezeAndCanBeLookedUp(string? variant)
    {
        var registry = Registered(new Definition { VariantDimension = variant });
        registry.Freeze();
        registry.All.Should().ContainSingle();
        registry.TryGet("fixture", "record", out var found).Should().BeTrue();
        found!.CanonicalStates.Should().Equal("Draft", "Approved", "Cancelled");
        registry.TryGet("fixture", "missing", out var absent).Should().BeFalse();
        absent.Should().BeNull();
    }

    [Fact]
    public void DuplicateDetectionUsesBothModuleAndAggregate()
    {
        var registry = Registered(new Definition());
        registry.Register(new Definition { ModuleName = "other" }, typeof(FixtureState));
        registry.Register(new Definition { AggregateType = "another" }, typeof(FixtureState));
        registry.Freeze();
        registry.All.Should().HaveCount(3);
    }

    [Fact]
    public void MissingEnumNameIsRefusedAtFreeze()
    {
        ShouldRefuse(Registered(new Definition { CanonicalStates = ["Draft", "Approved"] }), "workflow.definition.states_mismatch");
    }

    [Fact]
    public void ExtraEnumNameIsRefusedAtFreeze()
    {
        ShouldRefuse(Registered(new Definition { CanonicalStates = ["Draft", "Approved", "Cancelled", "Extra"] }), "workflow.definition.states_mismatch");
    }

    [Fact]
    public void ReorderedEnumNamesAreRefusedAtFreeze()
    {
        ShouldRefuse(Registered(new Definition { CanonicalStates = ["Approved", "Draft", "Cancelled"] }), "workflow.definition.states_mismatch");
    }

    [Fact]
    public void MissingEnumBindingIsRefusedBeforeRegistration()
    {
        var registry = new WorkflowCanonicalRegistry(["fixture", "other"]);
        FluentActions.Invoking(() => registry.Register(new Definition(), null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void NonEnumBindingIsRefusedBeforeRegistration()
    {
        var registry = new WorkflowCanonicalRegistry(["fixture", "other"]);
        FluentActions.Invoking(() => registry.Register(new Definition(), typeof(string))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void MissingDefinitionIsRefusedBeforeRegistration()
    {
        var registry = new WorkflowCanonicalRegistry(["fixture", "other"]);
        FluentActions.Invoking(() => registry.Register(null!, typeof(FixtureState))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void FreezingAgainRetainsTheSameSnapshot()
    {
        var registry = Registered(new Definition());
        registry.Freeze();
        registry.Freeze();
        registry.All.Should().ContainSingle();
        registry.TryGet("fixture", "record", out var found).Should().BeTrue();
        found!.CanonicalStates.Should().Equal("Draft", "Approved", "Cancelled");
    }

    [Fact]
    public void FrozenDefinitionsDoNotRetainMutableCollections()
    {
        var states = new List<string> { "Draft", "Approved", "Cancelled" };
        var transitions = new List<CanonicalSlot> { new("Draft", "Approved"), new("Draft", "Cancelled") };
        var insertionPoints = new List<OverlayInsertionPoint> { new(new("Draft", "Approved")) };
        var blocked = new HashSet<CanonicalSlot> { new("Draft", "Cancelled") };
        var exits = new HashSet<CanonicalSlot> { new("Draft", "Cancelled") };
        var kinds = new HashSet<string> { "fixture.guard" };
        var allowList = new Dictionary<CanonicalSlot, IReadOnlySet<string>> { [new("Draft", "Approved")] = kinds };
        var registry = Registered(new Definition
        {
            CanonicalStates = states, Transitions = transitions, OverlayInsertionPoints = insertionPoints,
            OverlayInjectionBlocked = blocked, ExitBlockedWhileInOverlay = exits,
            AllowedGuardKinds = allowList, AllowedRoutingKinds = allowList,
        });
        registry.Freeze();
        states.Clear(); transitions.Clear(); insertionPoints.Clear(); blocked.Clear(); exits.Clear(); kinds.Clear(); allowList.Clear();
        var frozen = registry.All.Single();
        frozen.CanonicalStates.Should().HaveCount(3);
        frozen.Transitions.Should().HaveCount(2);
        frozen.OverlayInsertionPoints.Should().ContainSingle();
        frozen.OverlayInjectionBlocked.Should().ContainSingle();
        frozen.ExitBlockedWhileInOverlay.Should().ContainSingle();
        frozen.AllowedGuardKinds[new("Draft", "Approved")].Should().Equal("fixture.guard");
        frozen.AllowedRoutingKinds[new("Draft", "Approved")].Should().Equal("fixture.guard");
        MutationIsUnavailableOrRejected(registry.All, new Definition());
    }

    [Fact]
    public void PublicCompositionCreatesARegistryWithoutExposingItsImplementation()
    {
        var registry = WorkflowCanonicalRegistries.Create(["fixture", "other"]);
        registry.Register(new Definition(), typeof(FixtureState));
        registry.Freeze();
        registry.All.Should().ContainSingle();
        registry.GetType().IsPublic.Should().BeFalse();
    }

    [Theory]
    [InlineData("states")]
    [InlineData("transitions")]
    [InlineData("slots")]
    [InlineData("blocked")]
    [InlineData("exits")]
    [InlineData("guards")]
    [InlineData("routing")]
    [InlineData("nested-guards")]
    [InlineData("nested-routing")]
    public void FrozenOutputCollectionsCannotBeMutated(string collection)
    {
        var slot = new CanonicalSlot("Draft", "Approved");
        var kinds = new Dictionary<CanonicalSlot, IReadOnlySet<string>>
        {
            [slot] = new HashSet<string> { "fixture.guard" },
        };
        var registry = Registered(new Definition
        {
            CanonicalStates = new List<string> { "Draft", "Approved", "Cancelled" },
            Transitions = new List<CanonicalSlot> { new("Draft", "Approved"), new("Draft", "Cancelled") },
            OverlayInsertionPoints = new List<OverlayInsertionPoint> { new(slot) },
            OverlayInjectionBlocked = new HashSet<CanonicalSlot> { new("Draft", "Cancelled") },
            ExitBlockedWhileInOverlay = new HashSet<CanonicalSlot> { new("Draft", "Cancelled") },
            AllowedGuardKinds = kinds, AllowedRoutingKinds = kinds,
        });
        registry.Freeze();
        var frozen = registry.All.Single();
        registry.TryGet("fixture", "record", out var found).Should().BeTrue();
        found.Should().BeSameAs(frozen, "both registry views must expose the same immutable snapshot");
        var otherSlot = new CanonicalSlot("Approved", "Cancelled");
        var otherKinds = new KeyValuePair<CanonicalSlot, IReadOnlySet<string>>(otherSlot, new HashSet<string> { "fixture.other" });
        switch (collection)
        {
            case "states": MutationIsUnavailableOrRejected(frozen.CanonicalStates, "Extra"); break;
            case "transitions": MutationIsUnavailableOrRejected(frozen.Transitions, otherSlot); break;
            case "slots": MutationIsUnavailableOrRejected(frozen.OverlayInsertionPoints, new OverlayInsertionPoint(otherSlot)); break;
            case "blocked": MutationIsUnavailableOrRejected(frozen.OverlayInjectionBlocked, otherSlot); break;
            case "exits": MutationIsUnavailableOrRejected(frozen.ExitBlockedWhileInOverlay, otherSlot); break;
            case "guards": MutationIsUnavailableOrRejected(frozen.AllowedGuardKinds, otherKinds); break;
            case "routing": MutationIsUnavailableOrRejected(frozen.AllowedRoutingKinds, otherKinds); break;
            case "nested-guards": MutationIsUnavailableOrRejected(frozen.AllowedGuardKinds[slot], "fixture.other"); break;
            case "nested-routing": MutationIsUnavailableOrRejected(frozen.AllowedRoutingKinds[slot], "fixture.other"); break;
            default: throw new ArgumentOutOfRangeException(nameof(collection));
        }
    }

    private static void MutationIsUnavailableOrRejected<T>(IEnumerable<T> values, T extra)
    {
        var original = values.ToArray();
        if (values is ICollection<T> mutable)
        {
            FluentActions.Invoking(() => mutable.Add(extra)).Should().Throw<NotSupportedException>();
        }
        if (values is IList<T> indexed && indexed.Count > 0)
        {
            FluentActions.Invoking(() => indexed[0] = extra).Should().Throw<NotSupportedException>();
        }
        values.Should().Equal(original, "a frozen collection must retain its contents");
    }
    private static WorkflowCanonicalRegistry Registered(Definition definition)
    {
        var kinds = new Mock<IDecisionKindRegistry>();
        IDecisionKindDeclaration? declaration = new Mock<IDecisionKindDeclaration>().Object;
        kinds.Setup(x => x.TryGet(DecisionKindKey.From("fixture.guard"), out declaration)).Returns(true);
        var registry = new WorkflowCanonicalRegistry(["fixture", "other"], kinds.Object);
        registry.Register(definition, typeof(FixtureState));
        return registry;
    }

    private static void ShouldRefuse(WorkflowCanonicalRegistry registry, string code)
    {
        var exception = FluentActions.Invoking(registry.Freeze).Should().Throw<WorkflowDefinitionException>().Which;
        exception.ErrorCode.Should().Be(code);
        exception.Message.Should().Contain("fixture").And.Contain("record");
    }

    private enum FixtureState { Draft = 0, Approved = 1, Cancelled = 2 }

    private sealed record Definition : IWorkflowCanonicalDefinition
    {
        public string ModuleName { get; init; } = "fixture";
        public string AggregateType { get; init; } = "record";
        public IReadOnlyList<string> CanonicalStates { get; init; } = ["Draft", "Approved", "Cancelled"];
        public IReadOnlyList<CanonicalSlot> Transitions { get; init; } = [new("Draft", "Approved"), new("Draft", "Cancelled")];
        public IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints { get; init; } = [new(new("Draft", "Approved"))];
        public IReadOnlySet<CanonicalSlot> OverlayInjectionBlocked { get; init; } = new HashSet<CanonicalSlot>();
        public IReadOnlySet<CanonicalSlot> ExitBlockedWhileInOverlay { get; init; } = new HashSet<CanonicalSlot>();
        public string? VariantDimension { get; init; }
        public WorkflowPermissions Permissions { get; init; } = new("fixture.workflow.read", "fixture.workflow.author", "fixture.workflow.approve", "fixture.workflow.branch-author");
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedGuardKinds { get; init; } = new Dictionary<CanonicalSlot, IReadOnlySet<string>>();
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedRoutingKinds { get; init; } = new Dictionary<CanonicalSlot, IReadOnlySet<string>>();
    }
}
