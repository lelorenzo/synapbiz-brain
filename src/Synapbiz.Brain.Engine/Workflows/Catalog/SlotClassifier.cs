using Nuvora.Workflows.Contracts.Catalog;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Catalog;

/// <summary>Derived slot policy; customisability is independent of classification.</summary>
public sealed record CatalogSlotClassification(CatalogEntryClassification Classification, bool Customisable, bool ExitBlockedWhileInOverlay);

/// <summary>Reads canonical graph declarations without changing workflow runtime semantics.</summary>
public static class SlotClassifier
{
    /// <summary>The optional type is the module's declared unconditional installer, never a tenant-selected overlay.</summary>
    public static CatalogSlotClassification Derive(IWorkflowCanonicalDefinition definition, CanonicalSlot slot, Type? unconditionalPlatformDefaultOverlay = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(slot);
        if (!definition.Transitions.Contains(slot))
        {
            throw new InvalidOperationException($"Unknown slot {definition.ModuleName}.{definition.AggregateType}.{slot.From}->{slot.To}.");
        }
        var insertion = definition.OverlayInsertionPoints.SingleOrDefault(point => point.Slot == slot);
        if (insertion?.Required == true)
        {
            throw new InvalidOperationException($"Required insertion {slot.From}->{slot.To} is refused until the engine enforces Required.");
        }
        if (unconditionalPlatformDefaultOverlay is not null && insertion is null)
        {
            throw new InvalidOperationException($"DefaultOverridable requires an insertion point: {slot.From}->{slot.To}.");
        }
        var insertionClassification = unconditionalPlatformDefaultOverlay is null
            ? CatalogEntryClassification.OptionalOff : CatalogEntryClassification.DefaultOverridable;
        var classification = insertion is null ? CatalogEntryClassification.Fixed : insertionClassification;
        return new(classification,
            definition.AllowedGuardKinds.TryGetValue(slot, out var guards) && guards.Count > 0
                || definition.AllowedRoutingKinds.TryGetValue(slot, out var routing) && routing.Count > 0,
            definition.ExitBlockedWhileInOverlay.Contains(slot));
    }
}
