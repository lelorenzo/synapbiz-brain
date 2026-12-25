using System.Text.RegularExpressions;
using Nuvora.Decisions.Contracts;
using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Registry;

internal static partial class CanonicalDefinitionValidator
{
    internal static void Validate(IWorkflowCanonicalDefinition definition, Type canonicalStateType, IReadOnlySet<string> loadedModuleIds,
        IDecisionKindRegistry? decisionKinds)
    {
        if (!loadedModuleIds.Contains(definition.ModuleName))
        {
            throw Refuse(definition, "module_unknown", "The module must be a loaded module.json identifier.");
        }
        if (string.IsNullOrEmpty(definition.AggregateType) || !KebabCase().IsMatch(definition.AggregateType))
        {
            throw Refuse(definition, "aggregate_type_invalid", "The aggregate type must be kebab-case.");
        }
        ValidateKinds(definition, decisionKinds);
        if (!definition.CanonicalStates.SequenceEqual(Enum.GetNames(canonicalStateType), StringComparer.Ordinal))
        {
            throw Refuse(definition, "states_mismatch", "Canonical states must equal the registered enum names in order.");
        }
        var states = definition.CanonicalStates.ToHashSet(StringComparer.Ordinal);
        if (definition.Transitions.Any(slot => !states.Contains(slot.From) || !states.Contains(slot.To)))
        {
            throw Refuse(definition, "unknown_state", "A canonical transition names an unknown state.");
        }
        var transitions = definition.Transitions.ToHashSet();
        if (transitions.Count != definition.Transitions.Count
            || definition.OverlayInsertionPoints.Select(point => point.Slot).Distinct().Count() != definition.OverlayInsertionPoints.Count)
        {
            throw Refuse(definition, "duplicate", "Canonical transition and insertion point pairs must be unique.");
        }
        foreach (var slot in definition.OverlayInsertionPoints.Select(point => point.Slot))
        {
            if (!transitions.Contains(slot))
            {
                throw Refuse(definition, "slot_not_a_transition", "An insertion point is not a declared canonical transition.");
            }
            if (definition.OverlayInjectionBlocked.Contains(slot))
            {
                throw Refuse(definition, "slot_blocked_and_open", "An insertion point is also blocked for overlay injection.");
            }
        }
        if (definition.VariantDimension is not null && !KebabCase().IsMatch(definition.VariantDimension))
        {
            throw Refuse(definition, "variant_invalid", "The variant dimension must be kebab-case.");
        }
        var permissions = definition.Permissions;
        if (permissions is null || string.IsNullOrWhiteSpace(permissions.Read)
            || string.IsNullOrWhiteSpace(permissions.Author) || string.IsNullOrWhiteSpace(permissions.Approve)
            || string.IsNullOrWhiteSpace(permissions.BranchAuthor))
        {
            throw Refuse(definition, "permissions_missing", "Read, author, approve and branch-author permissions must all be declared.");
        }
    }

    private static void ValidateKinds(IWorkflowCanonicalDefinition definition, IDecisionKindRegistry? decisionKinds)
    {
        foreach (var value in definition.AllowedGuardKinds.Values.Concat(definition.AllowedRoutingKinds.Values).SelectMany(kinds => kinds))
        {
            DecisionKindKey kind;
            try
            {
                kind = DecisionKindKey.From(value);
            }
            catch (DecisionEngineException)
            {
                throw Refuse(definition, "kind_invalid", $"Decision kind '{value}' has an invalid identifier.");
            }
            if (kind.Module != definition.ModuleName)
            {
                throw Refuse(definition, "kind_module_mismatch", $"Decision kind '{value}' belongs to another module.");
            }
            if (decisionKinds is null || !decisionKinds.TryGet(kind, out _))
            {
                throw Refuse(definition, "kind_not_registered", $"Decision kind '{value}' is not registered.");
            }
        }
    }

    internal static WorkflowDefinitionException Refuse(IWorkflowCanonicalDefinition definition, string reason, string message) =>
        new("workflow.definition." + reason, $"Canonical definition '{definition.ModuleName}/{definition.AggregateType}': {message}");

    [GeneratedRegex(@"\A[a-z][a-z0-9]*(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex KebabCase();
}
