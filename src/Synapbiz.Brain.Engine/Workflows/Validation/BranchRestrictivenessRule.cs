using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Validation;

public static class BranchRestrictivenessRule
{
    public static OverlayValidationError? Validate(OverlayDefinition tenant, OverlayDefinition branch)
    {
        var firstCode = tenant.States.Count == 0 ? null : tenant.States[0].Code;
        if (tenant.TenantId != branch.TenantId || tenant.Module != branch.Module || tenant.AggregateType != branch.AggregateType
            || tenant.Slot != branch.Slot || tenant.VariantKey != branch.VariantKey)
        {
            return Refuse(firstCode);
        }
        if (tenant.MovementPolicy == MovementPolicy.Sequential && branch.MovementPolicy == MovementPolicy.Free)
        {
            return Refuse(firstCode);
        }
        if (tenant.RoutingKind is not null && tenant.RoutingKind != branch.RoutingKind)
        {
            return Refuse(firstCode);
        }
        var firstApproval = tenant.States.FirstOrDefault(state => state.Kind == OverlayStateKind.Approval);
        if (tenant.RoutingKind is null && branch.RoutingKind is not null)
        {
            return Refuse(firstApproval?.Code ?? firstCode);
        }

        var previousIndex = -1;
        foreach (var original in tenant.States)
        {
            var index = FindIndex(branch.States, original.Code);
            if (index < 0)
            {
                return Refuse(original.Code);
            }
            if (index <= previousIndex)
            {
                return Refuse(original.Code);
            }
            var candidate = branch.States[index];
            if (original.Kind == OverlayStateKind.Approval && candidate.Kind != OverlayStateKind.Approval)
            {
                return Refuse(original.Code);
            }
            // A router may omit Approvals; a mandatory tenant Stage must not become routable.
            if (original.Kind == OverlayStateKind.Stage && branch.RoutingKind is not null && candidate.Kind != OverlayStateKind.Stage)
            {
                return Refuse(original.Code);
            }
            if (!PreservesControls(original, candidate))
            {
                return Refuse(original.Code);
            }
            previousIndex = index;
        }

        if (branch.MovementPolicy == MovementPolicy.Free)
        {
            var originalExits = tenant.States.Where(state => state.Kind == OverlayStateKind.Stage && state.CanExit).ToArray();
            foreach (var exit in branch.States.Where(state => state.Kind == OverlayStateKind.Stage && state.CanExit))
            {
                // Exact existing references prove a path preserves controls; arbitrary policy implication does not.
                if (!originalExits.Any(original => PreservesControls(original, exit)))
                {
                    return Refuse(exit.Code);
                }
            }
        }
        return null;
    }

    private static bool PreservesControls(OverlayStateDefinition original, OverlayStateDefinition candidate) =>
        (original.EntryGuardKind is null || original.EntryGuardKind == candidate.EntryGuardKind)
        && (original.RequiredPermission is null || original.RequiredPermission == candidate.RequiredPermission);

    private static int FindIndex(IReadOnlyList<OverlayStateDefinition> states, string code)
    {
        for (var index = 0; index < states.Count; index++)
        {
            if (states[index].Code == code)
            {
                return index;
            }
        }
        return -1;
    }

    private static OverlayValidationError Refuse(string? code) => new("workflow.overlay.branch_not_restrictive", code);
}
