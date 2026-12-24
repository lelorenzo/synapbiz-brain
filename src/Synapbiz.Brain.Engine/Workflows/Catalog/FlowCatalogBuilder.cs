using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Workflows.Contracts.Catalog;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Catalog;

/// <summary>Pure declaration-to-snapshot builder. Discovery, IO and readiness-provider reflection belong to the host's guards.</summary>
public static partial class FlowCatalogBuilder
{
    public static FlowCatalog Build(IEnumerable<IWorkflowCanonicalDefinition> definitions, IEnumerable<IDecisionKindDeclaration> kinds, IEnumerable<IModuleFlowCatalog> modules)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(modules);
        var definitionList = definitions.ToArray();
        var kindList = kinds.ToArray();
        var sharedFacts = kindList.SelectMany(kind => kind.Descriptor.Facts)
            .Where(fact => fact.CatalogFactId is not null).GroupBy(fact => fact.CatalogFactId!, StringComparer.Ordinal)
            .Select(group =>
            {
                Require(CatalogFactIdGrammar.IsValid(group.Key), $"Invalid catalogue fact identity {group.Key}.");
                Require(group.Select(fact => fact.Type).Distinct().Count() == 1, $"Catalogue fact {group.Key} has conflicting scalar types.");
                return new CatalogSharedFact(group.Key, group.First().Type.ToString());
            }).OrderBy(fact => fact.Id, StringComparer.Ordinal).ToArray();
        var moduleList = modules.ToArray();
        Unique(definitionList.Select(DefinitionId), "definition");
        Unique(kindList.Select(kind => kind.Descriptor.Key.Value), "kind");
        Unique(moduleList.Select(module => module.ModuleName), "module");
        var claims = moduleList.SelectMany(module => module.Entries.Select(entry => (module.ModuleName, Entry: entry))).ToArray();
        var entries = claims.Select(claim => claim.Entry).ToArray();
        Unique(entries.Select(entry => entry.Id), "entry");
        var kindIds = kindList.Select(kind => kind.Descriptor.Key.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var declaration in kindList)
        {
            Require(declaration.OwningModuleId == declaration.Descriptor.Key.Module, $"Kind {declaration.Descriptor.Key} has a different owner.");
        }
        foreach (var definition in definitionList)
        {
            ValidateDefinition(definition, kindIds);
        }
        var slots = definitionList.SelectMany(definition => definition.Transitions.Select(slot => SlotId(definition, slot))).ToHashSet(StringComparer.Ordinal);
        foreach (var claim in claims)
        {
            var entry = claim.Entry;
            ValidateEntry(entry, entries, slots, kindIds);
            var owningDefinition = definitionList.SingleOrDefault(definition => definition.Transitions.Any(slot => SlotId(definition, slot) == entry.Id));
            if (owningDefinition is not null)
            {
                Require(owningDefinition.ModuleName == claim.ModuleName, $"Slot {entry.Id} is not owned by {claim.ModuleName}.");
                Require(entry.AppliesWhen is null, $"Slot {entry.Id} requires an unconditional platform default.");
                Require(entry.DefaultRef is { MemberName: null }, $"Slot {entry.Id} requires an overlay type, not a constant.");
                Require(entry.Classification == CatalogEntryClassification.DefaultOverridable, $"Slot {entry.Id} has derived classification; only an unconditional default overlay may override it.");
                var slot = owningDefinition.Transitions.Single(slot => SlotId(owningDefinition, slot) == entry.Id);
                _ = SlotClassifier.Derive(owningDefinition, slot, entry.DefaultRef!.DeclaringType);
            }
        }
        var moduleNames = definitionList.Select(definition => definition.ModuleName)
            .Concat(kindList.Select(kind => kind.OwningModuleId)).Concat(moduleList.Select(module => module.ModuleName))
            .Concat(sharedFacts.Select(fact => fact.Id.Split('.')[0]))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return new(Freeze(moduleNames.Select(name =>
        {
            var module = moduleList.SingleOrDefault(candidate => candidate.ModuleName == name);
            var ownDefinitions = definitionList.Where(definition => definition.ModuleName == name).OrderBy(DefinitionId, StringComparer.Ordinal).ToArray();
            var ownEntries = module?.Entries ?? [];
            var ownKinds = kindList.Where(kind => kind.OwningModuleId == name).OrderBy(kind => kind.Descriptor.Key.Value, StringComparer.Ordinal);
            if (module is not null)
            {
                Unique(module.Flows.Select(flow => flow.Id), "flow");
                foreach (var entryId in ownEntries.Where(entry => entry.EntryType == FlowEntryType.DecisionKind).Select(entry => entry.Id))
                {
                    Require(ownKinds.Any(kind => kind.Descriptor.Key.Value == entryId), $"Decision entry {entryId} is not owned by {name}.");
                }
            }
            return new FlowCatalogModule(name, module?.DescriptionKeyPrefix ?? $"flows.{name}",
                Freeze(ownKinds.Select(kind => SnapshotKind(kind.Descriptor, ownEntries))),
                Freeze(ownDefinitions.Select(definition => SnapshotWorkflow(definition, ownEntries))),
                Freeze((module?.Flows ?? []).OrderBy(flow => flow.Id, StringComparer.Ordinal).Select(flow => SnapshotFlow(flow, ownDefinitions))),
                Freeze(ownEntries.OrderBy(entry => entry.Id, StringComparer.Ordinal).Select(entry => new CatalogEntry(entry.Id, entry.EntryType.ToString(),
                    entry.Classification, "declared", entry.DescriptionKey, entry.SettingKey, ReferenceName(entry.DefaultRef), Condition(entry.AppliesWhen), entry.ReadinessCheck))),
                Freeze(sharedFacts.Where(fact => fact.Id.StartsWith(name + ".", StringComparison.Ordinal))));
        })));
    }

    private static CatalogDecisionKind SnapshotKind(DecisionKindDescriptor kind, IReadOnlyList<FlowEntryDescriptor> entries)
    {
        var entry = entries.SingleOrDefault(candidate => candidate.EntryType == FlowEntryType.DecisionKind && candidate.Id == kind.Key.Value);
        var prefix = $"decisions.kinds.{kind.Key.Value}";
        return new(kind.Key.Value, kind.SchemaVersion, kind.EvaluationMode.ToString(), prefix + ".name",
            entry?.Classification, "declared", ReferenceName(entry?.DefaultRef),
            Condition(entry?.AppliesWhen), entry?.ReadinessCheck,
            Freeze(kind.Facts.OrderBy(fact => fact.Name, StringComparer.Ordinal).Select(fact => new CatalogFact(fact.Name, fact.Type.ToString(), fact.Nullable,
                $"{prefix}.facts.{fact.Name}", Freeze((fact.AllowedValues ?? []).Order(StringComparer.Ordinal).Select(value => new CatalogAllowedValue(value, $"{prefix}.values.{fact.Name}.{value}"))),
                fact.ComposedFromKind?.Value, Label(fact.LabelSource), fact.CatalogFactId))),
            Freeze(kind.OutcomeFields.OrderBy(field => field.Name, StringComparer.Ordinal).Select(field => new CatalogOutcome(field.Name, field.Type.ToString(), field.Nullable,
                $"{prefix}.outcomes.{field.Name}", Label(field.LabelSource)))),
            new(kind.ReadPermission, kind.AuthorPermission, kind.ApprovePermission, kind.ReadTracePermission),
            kind.RequiresTotalCoverage, kind.ContainsPersonalData, kind.MaxFactsBytes, DecisionKindSchemaFingerprint.Compute(kind));
    }

    private static CatalogWorkflow SnapshotWorkflow(IWorkflowCanonicalDefinition definition, IReadOnlyList<FlowEntryDescriptor> entries) => new(definition.AggregateType,
        Freeze(definition.CanonicalStates.Order(StringComparer.Ordinal)),
        Freeze(definition.Transitions.OrderBy(slot => slot.From, StringComparer.Ordinal).ThenBy(slot => slot.To, StringComparer.Ordinal).Select(slot =>
        {
            var declaredDefault = entries.SingleOrDefault(entry => entry.Id == SlotId(definition, slot));
            var classification = SlotClassifier.Derive(definition, slot, declaredDefault?.DefaultRef?.DeclaringType);
            return new CatalogSlot(SlotId(definition, slot), slot.From, slot.To, classification.Classification, declaredDefault is null ? "derived" : "declared", classification.Customisable,
                classification.ExitBlockedWhileInOverlay, ReferenceName(declaredDefault?.DefaultRef), null, null,
                Freeze<string>(definition.AllowedGuardKinds.TryGetValue(slot, out var guards) ? guards.Order(StringComparer.Ordinal) : []),
                Freeze<string>(definition.AllowedRoutingKinds.TryGetValue(slot, out var routing) ? routing.Order(StringComparer.Ordinal) : []));
        })), definition.VariantDimension,
        new(definition.Permissions.Read, definition.Permissions.Author, definition.Permissions.Approve, definition.Permissions.BranchAuthor));

    private static CatalogFlow SnapshotFlow(FlowDescriptor flow, IWorkflowCanonicalDefinition[] definitions)
    {
        Require(!string.IsNullOrWhiteSpace(flow.Id) && !string.IsNullOrWhiteSpace(flow.DescriptionKey), "Flow identity and description key are required.");
        return new(flow.Id, flow.DescriptionKey, Freeze(flow.Steps.Select(step =>
        {
            var definition = definitions.SingleOrDefault(candidate => candidate.AggregateType == step.AggregateType);
            if (definition is null)
            {
                Require(step.CanonicalOnlyStateType?.IsEnum == true && Enum.GetNames(step.CanonicalOnlyStateType).Length > 0,
                    $"Flow {flow.Id} aggregate {step.AggregateType} requires a definition or closed canonical-only enum.");
                Require(step.Slot is null, $"Flow {flow.Id} cannot name a slot without a registered definition.");
            }
            else
            {
                Require(step.CanonicalOnlyStateType is null, $"Flow {flow.Id} cannot shadow {step.AggregateType} with a canonical-only enum.");
                Require(step.Slot is null || definition.Transitions.Contains(step.Slot), $"Flow {flow.Id} names an unknown slot {step.Slot}.");
            }
            return new CatalogStep(step.AggregateType, step.Slot is null ? null : $"{step.Slot.From}->{step.Slot.To}", step.CanonicalOnlyStateType?.FullName,
                Freeze<string>(step.CanonicalOnlyStateType is null ? [] : Enum.GetNames(step.CanonicalOnlyStateType).Order(StringComparer.Ordinal)));
        })));
    }
    public static string SlotId(IWorkflowCanonicalDefinition definition, CanonicalSlot slot) => $"{DefinitionId(definition)}.{slot.From}->{slot.To}";
    private static string DefinitionId(IWorkflowCanonicalDefinition definition) => $"{definition.ModuleName}.{definition.AggregateType}";
    private static CatalogLabelSource? Label(ReferenceLabelSource? label) => label is null ? null : new(label.OwnerModule, label.EntityType);
    private static CatalogCondition? Condition(FlowCondition? condition) => condition is null ? null : new(condition.EntryOrSlotId, condition.Value);
    private static string? ReferenceName(FlowDefaultReference? reference)
    {
        if (reference is null) { return null; }
        var suffix = reference.MemberName is null ? "" : "." + reference.MemberName;
        return reference.DeclaringType.FullName + suffix;
    }
    private static System.Collections.ObjectModel.ReadOnlyCollection<T> Freeze<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    private static void Require(bool condition, string message)
    {
        if (!condition) { throw new InvalidOperationException(message); }
    }
    private static void Unique(IEnumerable<string> ids, string type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            Require(!string.IsNullOrWhiteSpace(id), $"Empty {type} identity.");
            Require(seen.Add(id), $"duplicate {type} {id}.");
        }
    }
}
