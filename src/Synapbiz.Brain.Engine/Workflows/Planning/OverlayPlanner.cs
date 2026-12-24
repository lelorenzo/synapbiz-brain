using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Contracts.Runtime;
using Nuvora.Workflows.Engine.Validation;

namespace Nuvora.Workflows.Engine.Planning;

/// <summary>Pure planning entry point; the caller supplies already resolved versions and routing applicability.</summary>
public static class OverlayPlanner
{
    /// <summary>Plans a requested move without applying aggregate methods, permissions, persistence or events.</summary>
    public static AdvancePlan Plan(IWorkflowCanonicalDefinition definition, OverlayDefinition? activeOverlay,
        OverlayDefinition? pinnedOverlay, OverlayParticipantSnapshot participant, AdvanceRequest request,
        IReadOnlySet<string>? applicableApprovals = null) =>
        OverlayPlanningRule.Plan(definition, activeOverlay, pinnedOverlay, participant, request, applicableApprovals);
}

internal static class OverlayPlanningRule
{
    internal static AdvancePlan Plan(IWorkflowCanonicalDefinition definition, OverlayDefinition? activeOverlay,
        OverlayDefinition? pinnedOverlay, OverlayParticipantSnapshot participant, AdvanceRequest request,
        IReadOnlySet<string>? applicableApprovals)
    {
        if (!ValidRequest(request))
        {
            return new Refused("workflow.advance.request_invalid");
        }
        var canonicalSlot = new CanonicalSlot(participant.CanonicalStatus, request.TargetCanonical!);
        if (!definition.CanonicalStates.Contains(participant.CanonicalStatus) ||
            (request.Action == AdvanceAction.Advance && !definition.Transitions.Contains(canonicalSlot)))
        {
            return new Refused("workflow.advance.transition_not_declared");
        }
        var inside = participant.OverlayCode is not null;
        if (!inside && request.Origin == AdvanceOrigin.System)
        {
            return new DirectCanonical(canonicalSlot.From, canonicalSlot.To);
        }


        if (!inside && (participant.PinnedVersion is not null || request.Action != AdvanceAction.Advance))
        {
            return new Refused("workflow.advance.position_invalid");
        }
        var overlay = inside ? pinnedOverlay : activeOverlay;
        if (inside && (overlay is null || participant.PinnedVersion is null || overlay.Version != participant.PinnedVersion))
        {
            return new Refused("workflow.advance.pinned_version_missing");
        }
        if (overlay is null)
        {
            return new DirectCanonical(canonicalSlot.From, canonicalSlot.To);
        }
        if (overlay.Version <= 0)
        {
            return new Refused("workflow.advance.version_invalid");
        }
        if ((overlay.BranchId is not null && overlay.BranchId != participant.BranchId) || overlay.VariantKey != participant.VariantKey)
        {
            return new Refused("workflow.overlay.scope_mismatch");
        }
        if (!inside && overlay.Slot != canonicalSlot)
        {
            return new Refused("workflow.overlay.slot_mismatch");
        }
        var validation = OverlayDefinitionValidator.Validate(definition, overlay);
        if (!validation.IsValid)
        {
            return new Refused(validation.Errors[0].Code);
        }
        if (inside && participant.CanonicalStatus != overlay.Slot.From)
        {
            return new Refused("workflow.advance.position_invalid");
        }
        if (applicableApprovals is not null && applicableApprovals.Any(code =>
            !overlay.States.Any(state => state.Code == code && state.Kind == OverlayStateKind.Approval)))
        {
            return new Refused("workflow.advance.applicability_invalid");
        }


        // Filtering traverses definition order; a routing set never supplies ordering or completion evidence.
        var states = overlay.States.Where(state => state.Kind == OverlayStateKind.Stage ||
            applicableApprovals is null || applicableApprovals.Contains(state.Code)).ToArray();
        if (!inside && states.Length == 0)
        {
            return new DirectCanonical(canonicalSlot.From, canonicalSlot.To);
        }
        if (!inside)
        {
            return new EnterOverlay(overlay.Slot, states[0].Code, overlay.Version, overlay.VersionId);
        }
        var current = Array.FindIndex(states, state => state.Code == participant.OverlayCode);
        if (current < 0)
        {
            return new Refused("workflow.advance.position_invalid");
        }
        if (request.Action == AdvanceAction.Advance && canonicalSlot != overlay.Slot)
        {
            if (definition.ExitBlockedWhileInOverlay.Contains(canonicalSlot))
            {
                return new Refused("workflow.advance.sibling_exit_blocked");
            }
            return new SiblingExit(canonicalSlot.From, canonicalSlot.To);
        }
        if (request.Action == AdvanceAction.Advance)
        {
            return Exit(overlay, states, current);
        }
        if (request.Action == AdvanceAction.Approve)
        {
            if (states[current].Kind != OverlayStateKind.Approval)
            {
                return new Refused("workflow.advance.approval_required");
            }
            // Only Approve completes the current Approval; the final applicable one finishes either policy.
            return current == states.Length - 1
                ? new ExitToCanonical(overlay.Slot.From, overlay.Slot.To)
                : new MoveOverlay(overlay.Slot, states[current + 1].Code, overlay.Version);
        }
        if (request.Action == AdvanceAction.Reject)
        {
            if (states[current].Kind != OverlayStateKind.Approval)
            {
                return new Refused("workflow.advance.approval_required");
            }
            var previousStage = states.Take(current).LastOrDefault(state => state.Kind == OverlayStateKind.Stage);
            return previousStage is null
                ? new ReturnToCanonical(overlay.Slot)
                : new MoveOverlay(overlay.Slot, previousStage.Code, overlay.Version);
        }
        return Move(overlay, states, current, request.TargetOverlayCode!);
    }

    private static AdvancePlan Exit(OverlayDefinition overlay, OverlayStateDefinition[] states, int current)
    {
        if (states.Skip(current).Any(state => state.Kind == OverlayStateKind.Approval))
        {
            return new Refused("workflow.advance.approval_required");
        }
        if (overlay.MovementPolicy == MovementPolicy.Sequential && current != states.Length - 1)
        {
            return new Refused("workflow.advance.out_of_sequence");
        }
        if (overlay.MovementPolicy == MovementPolicy.Free && !states[current].CanExit)
        {
            return new Refused("workflow.advance.cannot_exit");
        }
        return new ExitToCanonical(overlay.Slot.From, overlay.Slot.To);
    }

    private static AdvancePlan Move(OverlayDefinition overlay, OverlayStateDefinition[] states, int current, string targetCode)
    {
        var target = Array.FindIndex(states, state => state.Code == targetCode);
        if (target < 0)
        {
            return new Refused("workflow.overlay.cross_slot");
        }
        if (target == current)
        {
            return new Refused("workflow.advance.out_of_sequence");
        }
        if (target > current)
        {
            if (states[current].Kind == OverlayStateKind.Approval ||
                states.Skip(current + 1).Take(target - current - 1).Any(state => state.Kind == OverlayStateKind.Approval))
            {
                return new Refused("workflow.advance.approval_required");
            }
            if (overlay.MovementPolicy == MovementPolicy.Sequential && target != current + 1)
            {
                return new Refused("workflow.advance.out_of_sequence");
            }
        }
        return new MoveOverlay(overlay.Slot, states[target].Code, overlay.Version);
    }

    private static bool ValidRequest(AdvanceRequest request) =>
        request.Origin is AdvanceOrigin.Operator or AdvanceOrigin.System &&
        (request.Origin != AdvanceOrigin.System || request.Action == AdvanceAction.Advance) &&
        request.Action switch
        {
            AdvanceAction.Advance => !string.IsNullOrWhiteSpace(request.TargetCanonical) && request.TargetOverlayCode is null,
            AdvanceAction.Move => !string.IsNullOrWhiteSpace(request.TargetOverlayCode) && request.TargetCanonical is null,
            AdvanceAction.Approve or AdvanceAction.Reject => request.TargetCanonical is null && request.TargetOverlayCode is null,
            _ => false,
        };
}
