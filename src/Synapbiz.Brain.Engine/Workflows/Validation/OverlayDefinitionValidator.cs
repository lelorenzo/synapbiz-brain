using System.Text.RegularExpressions;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Validation;

public sealed record OverlayValidationError(string Code, string? StateCode);

public sealed record OverlayValidationResult(IReadOnlyList<OverlayValidationError> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

// Runtime options can supply these pure content limits without persistence inputs.
public sealed record OverlayValidationLimits(int MaxStates = 12, int MaxApprovals = 6, int MaxNameLength = 80, int MaxCodeLength = 64);

public static partial class OverlayDefinitionValidator
{
    public static OverlayValidationResult Validate(IWorkflowCanonicalDefinition definition, OverlayDefinition overlay,
        OverlayDefinition? tenantOverlay = null, OverlayValidationLimits? limits = null)
    {
        limits ??= new();
        var errors = new List<OverlayValidationError>();
        var firstCode = overlay.States.Count == 0 ? null : overlay.States[0].Code;
        Reject(overlay.Module != definition.ModuleName || overlay.AggregateType != definition.AggregateType, "workflow.overlay.definition_mismatch", firstCode);
        Reject(definition.OverlayInjectionBlocked.Contains(overlay.Slot), "workflow.overlay.slot_blocked", firstCode);
        Reject(!definition.OverlayInsertionPoints.Any(point => point.Slot == overlay.Slot), "workflow.overlay.slot_not_allowed", firstCode);
        Reject(overlay.MovementPolicy is not (MovementPolicy.Sequential or MovementPolicy.Free), "workflow.overlay.movement_invalid", firstCode);
        Reject(overlay.States.Count == 0, "workflow.overlay.states_required", null);
        Reject(definition.VariantDimension is not null && string.IsNullOrWhiteSpace(overlay.VariantKey), "workflow.overlay.variant_required", firstCode);
        Reject(definition.VariantDimension is null && overlay.VariantKey is not null, "workflow.overlay.variant_not_allowed", firstCode);
        Reject(!Allows(definition.AllowedRoutingKinds, overlay.Slot, overlay.RoutingKind), "workflow.overlay.routing_not_allowed", firstCode);
        Reject(overlay.States.Count > limits.MaxStates, "workflow.caps.states", overlay.States.Skip(limits.MaxStates).FirstOrDefault()?.Code);
        var approvals = overlay.States.Where(state => state.Kind == OverlayStateKind.Approval).ToArray();
        Reject(approvals.Length > limits.MaxApprovals, "workflow.caps.approvals", approvals.Skip(limits.MaxApprovals).FirstOrDefault()?.Code);

        var codes = new HashSet<string>(StringComparer.Ordinal);
        var approvalReached = false;
        foreach (var state in overlay.States)
        {
            Reject(state.Slot is not null && state.Slot != overlay.Slot, "workflow.overlay.cross_slot", state.Code);
            Reject(string.IsNullOrEmpty(state.Code) || state.Code.Length > limits.MaxCodeLength || !KebabCase().IsMatch(state.Code), "workflow.overlay.code_invalid", state.Code);
            Reject(!codes.Add(state.Code), "workflow.overlay.duplicate_code", state.Code);
            Reject(state.Kind is not (OverlayStateKind.Stage or OverlayStateKind.Approval), "workflow.overlay.kind_invalid", state.Code);
            Reject(string.IsNullOrWhiteSpace(state.DisplayNameEn) || string.IsNullOrWhiteSpace(state.DisplayNameEs), "workflow.overlay.name_required", state.Code);
            Reject(state.DisplayNameEn?.Length > limits.MaxNameLength || state.DisplayNameEs?.Length > limits.MaxNameLength, "workflow.caps.name_length", state.Code);
            Reject(!Allows(definition.AllowedGuardKinds, overlay.Slot, state.EntryGuardKind), "workflow.overlay.guard_not_allowed", state.Code);
            Reject(approvalReached && state.Kind == OverlayStateKind.Stage, "workflow.overlay.approval_not_at_end", state.Code);
            approvalReached |= state.Kind == OverlayStateKind.Approval;
        }
        Reject(overlay.MovementPolicy == MovementPolicy.Free && !overlay.States.Any(state => state.Kind == OverlayStateKind.Stage && state.CanExit), "workflow.overlay.free_exit_required", firstCode);
        if (errors.Count == 0 && tenantOverlay is not null)
        {
            var refusal = BranchRestrictivenessRule.Validate(tenantOverlay, overlay);
            if (refusal is not null)
            {
                errors.Add(refusal);
            }
        }
        return new(errors.AsReadOnly());

        void Reject(bool condition, string code, string? stateCode)
        {
            if (condition)
            {
                errors.Add(new(code, stateCode));
            }
        }
    }

    private static bool Allows(IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> kinds, CanonicalSlot slot, string? kind) =>
        kind is null || (kinds.TryGetValue(slot, out var allowed) && allowed.Contains(kind));

    [GeneratedRegex(@"\A[a-z][a-z0-9]*(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex KebabCase();
}
