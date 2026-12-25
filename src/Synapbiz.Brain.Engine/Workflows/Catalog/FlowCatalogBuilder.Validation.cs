using System.Reflection;
using Nuvora.Workflows.Contracts.Catalog;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Catalog;

public static partial class FlowCatalogBuilder
{
    private static void ValidateDefinition(IWorkflowCanonicalDefinition definition, HashSet<string> kindIds)
    {
        Unique(definition.Transitions.Select(slot => SlotId(definition, slot)), "slot");
        foreach (var pointSlot in definition.OverlayInsertionPoints.Select(point => point.Slot))
        {
            Require(definition.Transitions.Contains(pointSlot), $"Insertion point outside graph: {SlotId(definition, pointSlot)}.");
        }
        foreach (var slot in definition.AllowedGuardKinds.Keys.Concat(definition.AllowedRoutingKinds.Keys)
            .Concat(definition.OverlayInjectionBlocked).Concat(definition.ExitBlockedWhileInOverlay))
        {
            Require(definition.Transitions.Contains(slot), $"Constraint on slot outside graph: {SlotId(definition, slot)}.");
        }
        foreach (var kind in definition.AllowedRoutingKinds.Values.SelectMany(value => value).Concat(definition.AllowedGuardKinds.Values.SelectMany(value => value)))
        {
            Require(kindIds.Contains(kind), $"Dangling decision kind {kind} on {DefinitionId(definition)}.");
        }
        foreach (var slot in definition.Transitions)
        {
            Require(definition.CanonicalStates.Contains(slot.From) && definition.CanonicalStates.Contains(slot.To), $"Slot {SlotId(definition, slot)} references an unknown state.");
            _ = SlotClassifier.Derive(definition, slot);
        }
    }

    private static void ValidateEntry(FlowEntryDescriptor entry, FlowEntryDescriptor[] entries, HashSet<string> slots, HashSet<string> kinds)
    {
        Require(Enum.IsDefined(entry.EntryType) && Enum.IsDefined(entry.Classification), $"Invalid class/type on entry {entry.Id}.");
        Require(!string.IsNullOrWhiteSpace(entry.DescriptionKey), $"Missing description key on {entry.Id}.");
        Require(!entry.Id.Contains("->", StringComparison.Ordinal) || slots.Contains(entry.Id), $"Entry names unknown slot {entry.Id}.");
        Require(entry.EntryType != FlowEntryType.DecisionKind || kinds.Contains(entry.Id), $"Unknown decision entry {entry.Id}.");
        switch (entry.Classification)
        {
            case CatalogEntryClassification.Fixed:
                Require(entry.SettingKey is null && entry.EntryType is not (FlowEntryType.Setting or FlowEntryType.DecisionKind), $"Fixed entry {entry.Id} cannot name an overridable setting or decision kind.");
                Require(entry.DefaultRef is { MemberName: null } implementation && IsImplementationType(implementation.DeclaringType), $"Fixed entry {entry.Id} requires a closed implementing type.");
                break;
            case CatalogEntryClassification.DefaultOverridable:
                Require(entry.DefaultRef is not null, $"Entry {entry.Id} requires DefaultRef.");
                _ = ResolveDefault(entry);
                break;
            case CatalogEntryClassification.OptionalOff:
                Require(entry.EntryType == FlowEntryType.Setting && entry.DefaultRef?.MemberName is not null, $"OptionalOff {entry.Id} requires a boolean default constant.");
                Require(ResolveDefault(entry) is bool, $"OptionalOff {entry.Id} requires a boolean default constant.");
                Require(ResolveDefault(entry) is false, $"OptionalOff {entry.Id} requires a false default.");
                break;
            case CatalogEntryClassification.TenantMustDefine:
                Require(!string.IsNullOrWhiteSpace(entry.ReadinessCheck), $"Entry {entry.Id} requires ReadinessCheck.");
                break;
            default:
                throw new InvalidOperationException($"Invalid classification on {entry.Id}.");
        }
        if (entry.AppliesWhen is not { } condition) { return; }
        var target = entries.SingleOrDefault(candidate => candidate.Id == condition.EntryOrSlotId);
        Require(target is not null || slots.Contains(condition.EntryOrSlotId), $"Entry {entry.Id}: unknown AppliesWhen {condition.EntryOrSlotId}.");
        if (condition.Value is null) { return; }
        if (target is null || target.DefaultRef?.MemberName is not null && ResolveDefault(target) is bool)
        {
            Require(condition.Value is "true" or "false", $"Entry {entry.Id}: invalid boolean activation value {condition.Value}.");
        }
        else if (target.DefaultRef?.DeclaringType.GetField(target.DefaultRef.MemberName ?? "", BindingFlags.Public | BindingFlags.Static)?.FieldType is { IsEnum: true } enumType)
        {
            Require(Enum.GetNames(enumType).Contains(condition.Value, StringComparer.Ordinal), $"Entry {entry.Id}: invalid enum activation value {condition.Value}.");
        }
        else
        {
            throw new InvalidOperationException($"Entry {entry.Id}: activation value {condition.Value} has no declared closed domain on {condition.EntryOrSlotId}.");
        }
    }

    // Coded defaults such as ChannelSettlementPlatformDefault are static classes (abstract AND sealed in reflection).
    private static bool IsImplementationType(Type type) => type.IsClass && !type.ContainsGenericParameters && (!type.IsAbstract || type.IsSealed);

    private static object? ResolveDefault(FlowEntryDescriptor entry)
    {
        var reference = entry.DefaultRef!;
        if (reference.MemberName is null)
        {
            Require(IsImplementationType(reference.DeclaringType), $"Entry {entry.Id} requires a closed default type.");
            return reference.DeclaringType;
        }
        var field = reference.DeclaringType.GetField(reference.MemberName, BindingFlags.Public | BindingFlags.Static);
        Require(field?.IsLiteral == true, $"Entry {entry.Id}: DefaultRef {ReferenceName(reference)} is not a public constant.");
        return field!.GetRawConstantValue();
    }
}
