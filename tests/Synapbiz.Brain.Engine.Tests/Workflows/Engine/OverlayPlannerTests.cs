using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Contracts.Runtime;
using Nuvora.Workflows.Engine.Planning;

namespace Nuvora.UnitTests.Workflows.Engine;

public sealed class OverlayPlannerTests
{
    [Fact]
    public void NoOverlayReturnsDirectCanonical() => Plan(useDefault: false).Should().BeOfType<DirectCanonical>().Which.ToCanonical.Should().Be("Confirmed");

    [Fact]
    public void FirstRequestEntersFirstStateAndPinsVersion()
    {
        var result = Plan().Should().BeOfType<EnterOverlay>().Which;
        result.OverlayCode.Should().Be("intake");
        result.WorkflowVersion.Should().Be(3);
        result.Slot.Should().Be(PlannerFixtures.Slot);
    }

    [Fact]
    public void SequentialSkipIsOutOfSequence() => Refusal(Move("intake", "ready"), "workflow.advance.out_of_sequence");

    [Fact]
    public void SequentialNextStageSucceeds() => Move("intake", "qualified").Should().BeOfType<MoveOverlay>().Which.OverlayCode.Should().Be("qualified");

    [Fact]
    public void FreeSkipMovesToRequestedStage() => Move("intake", "ready", MovementPolicy.Free).Should().BeOfType<MoveOverlay>().Which.OverlayCode.Should().Be("ready");

    [Theory]
    [InlineData(MovementPolicy.Sequential)]
    [InlineData(MovementPolicy.Free)]
    public void BackwardWithinSlotIsAllowed(MovementPolicy policy) => Move("ready", "intake", policy).Should().BeOfType<MoveOverlay>();

    [Fact]
    public void OverlayMoveCannotCrossCanonicalSlots() => Refusal(Move("intake", "cancel-review"), "workflow.overlay.cross_slot");

    [Fact]
    public void UndeclaredBackwardCanonicalTransitionIsRefused() => Refusal(Plan(PlannerFixtures.Overlay(), PlannerFixtures.At("ready"), PlannerFixtures.Advance("Rejected")), "workflow.advance.transition_not_declared");

    [Fact]
    public void GenuinelyDeclaredBackwardEdgeRemainsAvailable()
    {
        var definition = new PlannerFixtures.Definition { Transitions = [new("Confirmed", "Draft")], OverlayInsertionPoints = [] };
        OverlayPlanner.Plan(definition, null, null, PlannerFixtures.At(null) with { CanonicalStatus = "Confirmed" }, PlannerFixtures.Advance("Draft")).Should().BeOfType<DirectCanonical>();
    }

    [Fact]
    public void SequentialLastStageExits() => Plan(PlannerFixtures.Overlay(), PlannerFixtures.At("ready")).Should().BeOfType<ExitToCanonical>().Which.ToCanonical.Should().Be("Confirmed");

    [Fact]
    public void SequentialEarlyStageCannotExit() => Refusal(Plan(PlannerFixtures.Overlay(), PlannerFixtures.At("intake")), "workflow.advance.out_of_sequence");

    [Fact]
    public void FreeCanExitStageExits() => Plan(PlannerFixtures.Overlay(MovementPolicy.Free), PlannerFixtures.At("intake")).Should().BeOfType<ExitToCanonical>();

    [Fact]
    public void FreeStageWithoutCanExitIsRefused()
    {
        var overlay = PlannerFixtures.Overlay(MovementPolicy.Free);
        overlay = overlay with { States = [overlay.States[0] with { CanExit = false }, .. overlay.States.Skip(1)] };
        Refusal(Plan(overlay, PlannerFixtures.At("intake")), "workflow.advance.cannot_exit");
    }

    [Fact]
    public void DeclaredSiblingTransitionExitsDespitePendingApprovals() => Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("intake"), PlannerFixtures.Advance("Cancelled")).Should().BeOfType<SiblingExit>();

    [Fact]
    public void ExplicitlyBlockedSiblingIsRefused()
    {
        var definition = new PlannerFixtures.Definition { ExitBlockedWhileInOverlay = new HashSet<CanonicalSlot> { new("Draft", "Cancelled") } };
        Refusal(OverlayPlanner.Plan(definition, null, PlannerFixtures.Overlay(), PlannerFixtures.At("ready"), PlannerFixtures.Advance("Cancelled")), "workflow.advance.sibling_exit_blocked");
    }

    [Fact]
    public void SystemOnEntry_BypassesOverlay() => Plan(request: PlannerFixtures.Advance() with { Origin = AdvanceOrigin.System }).Should().BeOfType<DirectCanonical>();

    [Fact]
    public void SystemBypassIgnoresUnusedInvalidOverlay() => Plan(PlannerFixtures.Overlay() with { MovementPolicy = MovementPolicy.None }, request: PlannerFixtures.Advance() with { Origin = AdvanceOrigin.System }).Should().BeOfType<DirectCanonical>();

    [Fact]
    public void SystemInsideOverlay_DoesNotSkipPendingApproval() => Refusal(
        Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("manager-approval"), PlannerFixtures.Advance() with { Origin = AdvanceOrigin.System }),
        "workflow.advance.approval_required");

    [Fact]
    public void SystemInsideOverlay_RespectsExitBlockedWhileInOverlay()
    {
        var definition = new PlannerFixtures.Definition { ExitBlockedWhileInOverlay = new HashSet<CanonicalSlot> { new("Draft", "Cancelled") } };
        Refusal(OverlayPlanner.Plan(definition, null, PlannerFixtures.Overlay(), PlannerFixtures.At("ready"),
            PlannerFixtures.Advance("Cancelled") with { Origin = AdvanceOrigin.System }), "workflow.advance.sibling_exit_blocked");
    }

    [Theory]
    [InlineData(MovementPolicy.Sequential)]
    [InlineData(MovementPolicy.Free)]
    public void UnpassedApplicableApprovalBlocksStageExit(MovementPolicy policy) => Refusal(Plan(PlannerFixtures.WithApprovals(policy), PlannerFixtures.At("ready")), "workflow.advance.approval_required");

    [Fact]
    public void FreeCannotSkipFirstRequiredApproval() => Refusal(Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("intake"), PlannerFixtures.Move("cfo-approval")), "workflow.advance.approval_required");

    [Fact]
    public void FreeCanEnterFirstRequiredApproval() => Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("intake"), PlannerFixtures.Move("manager-approval")).Should().BeOfType<MoveOverlay>();

    [Fact]
    public void NullApplicabilityKeepsEveryApproval() => Refusal(Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("ready")), "workflow.advance.approval_required");

    [Fact]
    public void EmptyRoutingOnEntry_ApprovalsOnly_GoesDirectCanonical()
    {
        var overlay = PlannerFixtures.WithApprovals() with { States = [PlannerFixtures.Approval("manager-approval"), PlannerFixtures.Approval("cfo-approval")] };
        Plan(overlay, approvals: new HashSet<string>()).Should().BeOfType<DirectCanonical>();
    }

    [Fact]
    public void FilteredApprovalsRetainDefinitionOrderDespiteSetEnumeration()
    {
        var selected = new HashSet<string> { "cfo-approval", "manager-approval" };
        var result = Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("ready"), PlannerFixtures.Move("manager-approval"), selected);
        result.Should().BeOfType<MoveOverlay>().Which.OverlayCode.Should().Be("manager-approval");
        Refusal(Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("ready"), PlannerFixtures.Move("cfo-approval"), selected), "workflow.advance.approval_required");
    }

    [Fact]
    public void NonApplicableApprovalMayBeSkipped() => Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("ready"), PlannerFixtures.Move("cfo-approval"), new HashSet<string> { "cfo-approval" }).Should().BeOfType<MoveOverlay>();

    [Fact]
    public void ApprovingFirstApprovalMovesToNextInOrder() => Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("manager-approval"), PlannerFixtures.Approve()).Should().BeOfType<MoveOverlay>().Which.OverlayCode.Should().Be("cfo-approval");

    [Theory]
    [InlineData(MovementPolicy.Sequential)]
    [InlineData(MovementPolicy.Free)]
    public void ApprovingFinalApplicableApprovalCompletesCanonicalTransition(MovementPolicy policy) => Plan(PlannerFixtures.WithApprovals(policy), PlannerFixtures.At("cfo-approval"), PlannerFixtures.Approve()).Should().BeOfType<ExitToCanonical>();

    [Theory]
    [InlineData(MovementPolicy.Sequential)]
    [InlineData(MovementPolicy.Free)]
    public void AdvanceAtFinalApprovalDoesNotCompleteIt(MovementPolicy policy) => Refusal(Plan(PlannerFixtures.WithApprovals(policy), PlannerFixtures.At("cfo-approval")), "workflow.advance.approval_required");

    [Fact]
    public void MoveFromApprovalCannotCompleteIt() => Refusal(Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("manager-approval"), PlannerFixtures.Move("cfo-approval")), "workflow.advance.approval_required");

    [Fact]
    public void ReturningToStageDoesNotReuseApprovalCompletion()
    {
        var overlay = PlannerFixtures.WithApprovals(MovementPolicy.Free);
        Plan(overlay, PlannerFixtures.At("manager-approval"), PlannerFixtures.Approve()).Should().BeOfType<MoveOverlay>();
        Plan(overlay, PlannerFixtures.At("cfo-approval"), PlannerFixtures.Move("intake")).Should().BeOfType<MoveOverlay>();
        Refusal(Plan(overlay, PlannerFixtures.At("intake")), "workflow.advance.approval_required");
    }

    [Fact]
    public void ApproveOnStageIsRefused() => Refusal(Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("ready"), PlannerFixtures.Approve()), "workflow.advance.approval_required");

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(int.MaxValue, false)]
    [InlineData(int.MaxValue, true)]
    public void InvalidMovementPolicyIsRefusedAtEntryAndPinnedBoundary(int value, bool insideOverlay)
    {
        var invalid = PlannerFixtures.Overlay() with { MovementPolicy = (MovementPolicy)value };
        Refusal(insideOverlay ? Plan(invalid, PlannerFixtures.At("intake"), PlannerFixtures.Move("qualified")) : Plan(invalid), "workflow.overlay.movement_invalid");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(int.MaxValue, false)]
    [InlineData(int.MaxValue, true)]
    public void InvalidStateKindIsRefusedAtEntryAndPinnedBoundary(int value, bool insideOverlay)
    {
        var invalid = PlannerFixtures.Overlay() with { States = [PlannerFixtures.Stage("intake") with { Kind = (OverlayStateKind)value }] };
        Refusal(insideOverlay ? Plan(invalid, PlannerFixtures.At("intake")) : Plan(invalid), "workflow.overlay.kind_invalid");
    }

    [Theory]
    [InlineData(MovementPolicy.Sequential)]
    [InlineData(MovementPolicy.Free)]
    public void ValidPolicyAndStateKindsAreAccepted(MovementPolicy policy) => Plan(PlannerFixtures.WithApprovals(policy)).Should().BeOfType<EnterOverlay>();

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void MalformedRequestIsRefusedIncludingSystemBypass(int sample)
    {
        var requests = new[] { new AdvanceRequest(AdvanceAction.Advance, AdvanceOrigin.System), new(AdvanceAction.Advance, AdvanceOrigin.Operator, "Confirmed", "intake"), new(AdvanceAction.Move, AdvanceOrigin.Operator), new((AdvanceAction)99, AdvanceOrigin.Operator, "Confirmed"), new(AdvanceAction.Advance, (AdvanceOrigin)99, "Confirmed") };
        Refusal(Plan(request: requests[sample]), "workflow.advance.request_invalid");
    }

    [Fact]
    public void UnknownCanonicalStatusIsRefused() => Refusal(Plan(null, PlannerFixtures.At(null) with { CanonicalStatus = "Unknown" }), "workflow.advance.transition_not_declared");

    [Fact]
    public void MoveOutsideOverlayIsRefused() => Refusal(Plan(request: PlannerFixtures.Move("ready")), "workflow.advance.position_invalid");

    [Fact]
    public void ApproveOutsideOverlayIsRefused() => Refusal(Plan(request: PlannerFixtures.Approve()), "workflow.advance.position_invalid");

    [Fact]
    public void UnknownOverlayPositionIsRefused() => Refusal(Plan(PlannerFixtures.Overlay(), PlannerFixtures.At("unknown")), "workflow.advance.position_invalid");

    [Fact]
    public void PinnedCanonicalStatusMustMatchSlotFrom() => Refusal(Plan(PlannerFixtures.Overlay(), PlannerFixtures.At("intake") with { CanonicalStatus = "Confirmed" }, PlannerFixtures.Move("qualified")), "workflow.advance.position_invalid");

    [Fact]
    public void UnattachedPinnedVersionIsRefused() => Refusal(Plan(participant: PlannerFixtures.At(null) with { PinnedVersion = 3 }), "workflow.advance.position_invalid");

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(int.MinValue, false)]
    [InlineData(int.MinValue, true)]
    public void NonPositiveSelectedVersionIsRefused(int version, bool insideOverlay)
    {
        var overlay = PlannerFixtures.Overlay(version: version);
        var participant = PlannerFixtures.At("intake") with { PinnedVersion = version };
        Refusal(insideOverlay ? Plan(overlay, participant, PlannerFixtures.Move("qualified")) : Plan(overlay), "workflow.advance.version_invalid");
    }

    [Fact]
    public void WrongEntrySlotIsRefused() => Refusal(Plan(PlannerFixtures.Overlay() with { Slot = new("Draft", "Cancelled") }), "workflow.overlay.slot_mismatch");

    [Fact]
    public void InvalidSelectedOverlayIsRefused() => Refusal(Plan(PlannerFixtures.Overlay() with { States = [] }), "workflow.overlay.states_required");

    [Fact]
    public void SelectedOverlayOwnerMustMatch() => Refusal(Plan(PlannerFixtures.Overlay() with { Module = "other" }), "workflow.overlay.definition_mismatch");

    [Fact]
    public void SelectedBranchMustMatchParticipant() => Refusal(Plan(PlannerFixtures.Overlay() with { BranchId = Guid.Parse("66666666-1111-1111-1111-111111111111") }), "workflow.overlay.scope_mismatch");

    [Fact]
    public void TenantOverlayAllowsBranchParticipant() => Plan(participant: PlannerFixtures.At(null) with { BranchId = Guid.Parse("66666666-1111-1111-1111-111111111111") }).Should().BeOfType<EnterOverlay>();

    [Fact]
    public void SelectedVariantMustMatchParticipant()
    {
        var definition = new PlannerFixtures.Definition { VariantDimension = "pipeline" };
        Refusal(OverlayPlanner.Plan(definition, PlannerFixtures.Overlay() with { VariantKey = "retail" }, null, PlannerFixtures.At(null) with { VariantKey = "wholesale" }, PlannerFixtures.Advance()), "workflow.overlay.scope_mismatch");
    }

    [Fact]
    public void SuppliedApplicabilityMustNameApprovals() => Refusal(Plan(PlannerFixtures.WithApprovals(), approvals: new HashSet<string> { "intake" }), "workflow.advance.applicability_invalid");

    [Fact]
    public void NonApplicableCurrentApprovalIsRefused() => Refusal(Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("manager-approval"), PlannerFixtures.Approve(), new HashSet<string> { "cfo-approval" }), "workflow.advance.position_invalid");

    [Fact]
    public void NoOpMovementIsRefused() => Refusal(Move("intake", "intake"), "workflow.advance.out_of_sequence");

    [Fact]
    public void RejectWithoutAnOverlayPositionIsRefused() => Refusal(Plan(request: new(AdvanceAction.Reject, AdvanceOrigin.Operator)), "workflow.advance.position_invalid");

    [Fact]
    public void LastApplicableApprovalCanPrecedeLastDefinedApproval() => Plan(PlannerFixtures.WithApprovals(MovementPolicy.Free), PlannerFixtures.At("manager-approval"), PlannerFixtures.Approve(), new HashSet<string> { "manager-approval" }).Should().BeOfType<ExitToCanonical>();

    [Fact]
    public void EmptyRoutingInsideOverlay_DoesNotBypassSequentialOrExitRules()
    {
        var overlay = PlannerFixtures.Overlay();
        var participant = PlannerFixtures.At("intake");
        var approvals = new HashSet<string>();
        Refusal(Plan(overlay, participant, PlannerFixtures.Advance(), approvals), "workflow.advance.out_of_sequence");
        Plan(overlay, participant, PlannerFixtures.Move("qualified"), approvals)
            .Should().BeOfType<MoveOverlay>().Which.OverlayCode.Should().Be("qualified");
    }

    [Fact]
    public void EmptyRoutingOnEntry_WithStages_EntersTheFirstStage() => Plan(PlannerFixtures.WithApprovals(), approvals: new HashSet<string>())
        .Should().BeOfType<EnterOverlay>().Which.OverlayCode.Should().Be("intake");

    [Fact]
    public void EmptyRoutingInsideOverlay_AtFilteredApproval_IsPositionInvalid() => Refusal(Plan(PlannerFixtures.WithApprovals(), PlannerFixtures.At("manager-approval"), PlannerFixtures.Advance(), new HashSet<string>()), "workflow.advance.position_invalid");

    [Fact]
    public void MatchingBranchAndVariantAreAccepted()
    {
        var branch = Guid.Parse("66666666-1111-1111-1111-111111111111");
        var overlay = PlannerFixtures.Overlay() with { BranchId = branch, VariantKey = "retail" };
        var participant = PlannerFixtures.At(null) with { BranchId = branch, VariantKey = "retail" };
        OverlayPlanner.Plan(new PlannerFixtures.Definition { VariantDimension = "pipeline" }, overlay, null, participant, PlannerFixtures.Advance()).Should().BeOfType<EnterOverlay>();
    }

    [Fact]
    public void ApprovalOnlySequentialOverlayEntersFirstApplicableApproval()
    {
        var overlay = PlannerFixtures.WithApprovals() with { States = [PlannerFixtures.Approval("manager-approval"), PlannerFixtures.Approval("cfo-approval")] };
        Plan(overlay, approvals: new HashSet<string> { "cfo-approval" }).Should().BeOfType<EnterOverlay>().Which.OverlayCode.Should().Be("cfo-approval");
    }
    internal static void Refusal(AdvancePlan plan, string code) => plan.Should().BeOfType<Refused>().Which.Code.Should().Be(code);
    private static AdvancePlan Move(string from, string to, MovementPolicy policy = MovementPolicy.Sequential) => Plan(PlannerFixtures.Overlay(policy), PlannerFixtures.At(from), PlannerFixtures.Move(to));
    private static AdvancePlan Plan(OverlayDefinition? overlay = null, OverlayParticipantSnapshot? participant = null, AdvanceRequest? request = null, IReadOnlySet<string>? approvals = null, bool useDefault = true)
    {
        overlay ??= useDefault ? PlannerFixtures.Overlay() : null;
        participant ??= PlannerFixtures.At(null);
        return OverlayPlanner.Plan(new PlannerFixtures.Definition(), participant.OverlayCode is null ? overlay : null, participant.OverlayCode is null ? null : overlay, participant, request ?? PlannerFixtures.Advance(), approvals);
    }
}

internal static class PlannerFixtures
{
    internal static CanonicalSlot Slot { get; } = new("Draft", "Confirmed");
    internal static OverlayStateDefinition Stage(string code) => new() { Code = code, Kind = OverlayStateKind.Stage, DisplayNameEn = code, DisplayNameEs = code };
    internal static OverlayStateDefinition Approval(string code) => Stage(code) with { Kind = OverlayStateKind.Approval, RequiredPermission = "fixture.approve" };
    internal static OverlayDefinition Overlay(MovementPolicy policy = MovementPolicy.Sequential, int version = 3) => new() { TenantId = Guid.Parse("62662626-0000-0000-0000-000000000001"), Module = "fixture", AggregateType = "order", Slot = Slot, Version = version, MovementPolicy = policy, States = [Stage("intake"), Stage("qualified"), Stage("ready")] };
    internal static OverlayDefinition WithApprovals(MovementPolicy policy = MovementPolicy.Sequential) => Overlay(policy) with { States = [Stage("intake"), Stage("qualified"), Stage("ready"), Approval("manager-approval"), Approval("cfo-approval")] };
    internal static OverlayParticipantSnapshot At(string? code) => new("Draft", code, code is null ? null : 3, null, null);
    internal static AdvanceRequest Advance(string target = "Confirmed") => new(AdvanceAction.Advance, AdvanceOrigin.Operator, target);
    internal static AdvanceRequest Move(string target) => new(AdvanceAction.Move, AdvanceOrigin.Operator, TargetOverlayCode: target);
    internal static AdvanceRequest Approve() => new(AdvanceAction.Approve, AdvanceOrigin.Operator);
    internal sealed record Definition : IWorkflowCanonicalDefinition
    {
        public string ModuleName => "fixture";
        public string AggregateType => "order";
        public IReadOnlyList<string> CanonicalStates => ["Draft", "Confirmed", "Cancelled", "Rejected"];
        public IReadOnlyList<CanonicalSlot> Transitions { get; init; } = [Slot, new("Draft", "Cancelled")];
        public IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints { get; init; } = [new(Slot), new(new("Draft", "Cancelled"))];
        public IReadOnlySet<CanonicalSlot> OverlayInjectionBlocked => new HashSet<CanonicalSlot>();
        public IReadOnlySet<CanonicalSlot> ExitBlockedWhileInOverlay { get; init; } = new HashSet<CanonicalSlot>();
        public string? VariantDimension { get; init; }
        public WorkflowPermissions Permissions => new("fixture.read", "fixture.author", "fixture.approve", "fixture.branch-author");
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedGuardKinds => new Dictionary<CanonicalSlot, IReadOnlySet<string>>();
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedRoutingKinds => new Dictionary<CanonicalSlot, IReadOnlySet<string>>();
    }
}
