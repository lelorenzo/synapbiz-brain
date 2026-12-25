using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Engine.Validation;

namespace Nuvora.UnitTests.Workflows.Engine;

public sealed class OverlayDefinitionValidatorTests
{
    [Fact]
    public void BlockedSlotNamesItsState() => Refused(OverlayFixtures.Overlay() with
    { Slot = new("Confirmed", "Cancelled") }, "workflow.overlay.slot_blocked", "legal-review");

    [Fact]
    public void UndeclaredInsertionSlotIsRefused() => Refused(OverlayFixtures.Overlay() with
    { Slot = new("Draft", "Cancelled") }, "workflow.overlay.slot_not_allowed", "legal-review");

    [Theory]
    [InlineData("other", "order")]
    [InlineData("fixture", "other")]
    public void OverlayMustMatchCanonicalOwner(string module, string aggregate) => Refused(
        OverlayFixtures.Overlay() with { Module = module, AggregateType = aggregate },
        "workflow.overlay.definition_mismatch", "legal-review");

    [Fact]
    public void CrossSlotStateIsRefused() => Refused(WithState(OverlayFixtures.State() with
    { Slot = new("Draft", "Cancelled") }), "workflow.overlay.cross_slot", "legal-review");

    [Theory]
    [InlineData("")]
    [InlineData("Legal-review")]
    [InlineData("legal_review")]
    [InlineData("legal--review")]
    [InlineData("-legal")]
    [InlineData("legal-")]
    [InlineData("legal\n")]
    [InlineData(" legal")]
    [InlineData("legal ")]
    public void InvalidKebabCodeIsRefused(string code) => Refused(WithState(OverlayFixtures.State(code)),
        "workflow.overlay.code_invalid", code);

    [Fact]
    public void OverlongCodeIsRefused() => Refused(WithState(OverlayFixtures.State(new string('a', 65))),
        "workflow.overlay.code_invalid", new string('a', 65));

    [Fact]
    public void DuplicateCodeIsRefused() => Refused(OverlayFixtures.Overlay() with
    { States = [OverlayFixtures.State(), OverlayFixtures.State()] }, "workflow.overlay.duplicate_code", "legal-review");

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "")]
    [InlineData(true, " \n")]
    [InlineData(false, " \n")]
    public void BothTranslatedNamesAreRequired(bool english, string missing) => Refused(WithState(
        OverlayFixtures.State() with { DisplayNameEn = english ? missing : "Legal review", DisplayNameEs = english ? "Revisión legal" : missing }),
        "workflow.overlay.name_required", "legal-review");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OverlongTranslatedNameIsRefused(bool english) => Refused(WithState(OverlayFixtures.State() with
    { DisplayNameEn = english ? new string('a', 81) : "Legal review", DisplayNameEs = english ? "Revisión legal" : new string('a', 81) }),
        "workflow.caps.name_length", "legal-review");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(int.MaxValue)]
    public void NoneAndUnknownStateKindsAreRefused(int kind) => Refused(WithState(OverlayFixtures.State() with
    { Kind = (OverlayStateKind)kind }), "workflow.overlay.kind_invalid", "legal-review");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(int.MaxValue)]
    public void NoneAndUnknownMovementPoliciesAreRefused(int policy) => Refused(OverlayFixtures.Overlay() with
    { MovementPolicy = (MovementPolicy)policy }, "workflow.overlay.movement_invalid", "legal-review");

    [Fact]
    public void ApprovalBeforeAStageIsRefused() => Refused(OverlayFixtures.Overlay() with
    { States = [OverlayFixtures.Approval(), OverlayFixtures.State()] }, "workflow.overlay.approval_not_at_end", "legal-review");

    [Fact]
    public void FreeNeedsAnExitEnabledStage() => Refused(OverlayFixtures.Overlay() with
    { MovementPolicy = MovementPolicy.Free, States = [OverlayFixtures.State() with { CanExit = false }, OverlayFixtures.Approval()] },
        "workflow.overlay.free_exit_required", "legal-review");

    [Fact]
    public void EmptyOverlayIsRefused() => Refused(OverlayFixtures.Overlay() with { States = [] }, "workflow.overlay.states_required", null);

    [Fact]
    public void DisallowedGuardNamesTheState() => Refused(WithState(OverlayFixtures.State() with
    { EntryGuardKind = "unrelated.guard" }), "workflow.overlay.guard_not_allowed", "legal-review");

    [Fact]
    public void DisallowedRoutingIsRefused() => Refused(OverlayFixtures.Overlay() with
    { RoutingKind = "unrelated.routing" }, "workflow.overlay.routing_not_allowed", "legal-review");

    [Fact]
    public void GuardFromAnotherSlotIsRefused() => Refused(WithState(OverlayFixtures.State() with
    { EntryGuardKind = "fixture.other_guard" }), "workflow.overlay.guard_not_allowed", "legal-review");

    [Fact]
    public void RoutingFromAnotherSlotIsRefused() => Refused(OverlayFixtures.Overlay() with
    { RoutingKind = "fixture.other_routing" }, "workflow.overlay.routing_not_allowed", "legal-review");

    [Fact]
    public void MissingSlotAllowListDeniesSuppliedKinds()
    {
        var definition = new OverlayFixtures.Definition { AllowedGuardKinds = new Dictionary<CanonicalSlot, IReadOnlySet<string>>(), AllowedRoutingKinds = new Dictionary<CanonicalSlot, IReadOnlySet<string>>() };
        var overlay = WithState(OverlayFixtures.State() with { EntryGuardKind = "fixture.order_guard" }) with { RoutingKind = "fixture.order_routing" };
        Refused(overlay, "workflow.overlay.guard_not_allowed", "legal-review", definition);
        Refused(overlay, "workflow.overlay.routing_not_allowed", "legal-review", definition);
        OverlayDefinitionValidator.Validate(definition, OverlayFixtures.Overlay()).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n")]
    public void VariantDimensionRequiresAKey(string? key) => Refused(OverlayFixtures.Overlay() with { VariantKey = key },
        "workflow.overlay.variant_required", "legal-review", new() { VariantDimension = "pipeline" });

    [Fact]
    public void VariantKeyIsForbiddenWithoutADimension() => Refused(OverlayFixtures.Overlay() with { VariantKey = "retail" },
        "workflow.overlay.variant_not_allowed", "legal-review");

    [Fact]
    public void ThirteenStatesExceedTheCap() => Refused(OverlayFixtures.Overlay() with
    { States = Enumerable.Range(1, 13).Select(i => OverlayFixtures.State($"stage-{i}")).ToArray() }, "workflow.caps.states", "stage-13");

    [Fact]
    public void SevenApprovalsExceedTheCap() => Refused(OverlayFixtures.Overlay() with
    { States = Enumerable.Range(1, 7).Select(i => OverlayFixtures.Approval($"approval-{i}")).ToArray() }, "workflow.caps.approvals", "approval-7");

    [Fact]
    public void TwelveStatesAndSixApprovalsAreAccepted()
    {
        var states = Enumerable.Range(1, 6).Select(i => OverlayFixtures.State($"stage-{i}"))
            .Concat(Enumerable.Range(1, 6).Select(i => OverlayFixtures.Approval($"approval-{i}"))).ToArray();
        OverlayDefinitionValidator.Validate(new OverlayFixtures.Definition(), OverlayFixtures.Overlay() with { States = states }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(64, 80)]
    public void CodeAndNameBoundariesAreAccepted(int codeLength, int nameLength)
    {
        var state = OverlayFixtures.State(new string('a', codeLength)) with { DisplayNameEn = new string('a', nameLength), DisplayNameEs = new string('b', nameLength) };
        OverlayDefinitionValidator.Validate(new OverlayFixtures.Definition(), WithState(state)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(MovementPolicy.Sequential)]
    [InlineData(MovementPolicy.Free)]
    public void BothPoliciesAndBothStateKindsAreAccepted(MovementPolicy policy)
    {
        var overlay = OverlayFixtures.Overlay() with { MovementPolicy = policy, States = [OverlayFixtures.State(), OverlayFixtures.Approval()] };
        OverlayDefinitionValidator.Validate(new OverlayFixtures.Definition(), overlay).IsValid.Should().BeTrue();
    }

    [Fact]
    public void AllowedSlotKindsAndExplicitMatchingStateSlotAreAccepted()
    {
        var overlay = WithState(OverlayFixtures.State() with { EntryGuardKind = "fixture.order_guard", Slot = OverlayFixtures.Slot }) with { RoutingKind = "fixture.order_routing", VariantKey = "retail" };
        OverlayDefinitionValidator.Validate(new OverlayFixtures.Definition { VariantDimension = "pipeline" }, overlay).IsValid.Should().BeTrue();
    }

    private static OverlayDefinition WithState(OverlayStateDefinition state) => OverlayFixtures.Overlay() with { States = [state] };

    private static void Refused(OverlayDefinition overlay, string code, string? state, OverlayFixtures.Definition? definition = null)
    {
        var result = OverlayDefinitionValidator.Validate(definition ?? new(), overlay);
        result.IsValid.Should().BeFalse($"{code} must reject state '{state}'");
        result.Errors.Should().Contain(error => error.Code == code && error.StateCode == state,
            $"{code} must identify state '{state}'");
    }
}

internal static class OverlayFixtures
{
    internal static CanonicalSlot Slot { get; } = new("Draft", "Confirmed");
    internal static OverlayStateDefinition State(string code = "legal-review") => new()
    { Code = code, DisplayNameEn = "Legal review", DisplayNameEs = "Revisión legal", Kind = OverlayStateKind.Stage };
    internal static OverlayStateDefinition Approval(string code = "cfo-approval") => State(code) with { Kind = OverlayStateKind.Approval, RequiredPermission = "fixture.cfo.approve" };
    internal static OverlayDefinition Overlay() => new()
    {
        TenantId = Guid.Parse("62662626-0000-0000-0000-000000000001"), Module = "fixture", AggregateType = "order",
        Slot = Slot, Version = 1, MovementPolicy = MovementPolicy.Sequential, States = [State()],
    };

    internal sealed record Definition : IWorkflowCanonicalDefinition
    {
        public string ModuleName => "fixture";
        public string AggregateType => "order";
        public IReadOnlyList<string> CanonicalStates => ["Draft", "Confirmed", "Cancelled"];
        public IReadOnlyList<CanonicalSlot> Transitions => [Slot, new("Draft", "Cancelled"), new("Confirmed", "Cancelled")];
        public IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints => [new(Slot)];
        public IReadOnlySet<CanonicalSlot> OverlayInjectionBlocked => new HashSet<CanonicalSlot> { new("Confirmed", "Cancelled") };
        public IReadOnlySet<CanonicalSlot> ExitBlockedWhileInOverlay => new HashSet<CanonicalSlot>();
        public string? VariantDimension { get; init; }
        public WorkflowPermissions Permissions => new("fixture.read", "fixture.author", "fixture.approve", "fixture.branch-author");
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedGuardKinds { get; init; } = new Dictionary<CanonicalSlot, IReadOnlySet<string>>
        { [Slot] = new HashSet<string> { "fixture.order_guard", "fixture.additional_guard" }, [new("Confirmed", "Cancelled")] = new HashSet<string> { "fixture.other_guard" } };
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedRoutingKinds { get; init; } = new Dictionary<CanonicalSlot, IReadOnlySet<string>>
        { [Slot] = new HashSet<string> { "fixture.order_routing", "fixture.additional_routing" }, [new("Confirmed", "Cancelled")] = new HashSet<string> { "fixture.other_routing" } };
    }
}
