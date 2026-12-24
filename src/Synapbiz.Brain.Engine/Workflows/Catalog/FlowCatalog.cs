using Nuvora.Workflows.Contracts.Catalog;

namespace Nuvora.Workflows.Engine.Catalog;

/// <summary>Immutable, tenant-independent snapshot. No live module descriptor collections escape the builder.</summary>
public sealed record FlowCatalog(IReadOnlyList<FlowCatalogModule> Modules);
public sealed record FlowCatalogModule(string Module, string DescriptionKeyPrefix, IReadOnlyList<CatalogDecisionKind> DecisionKinds,
    IReadOnlyList<CatalogWorkflow> Workflows, IReadOnlyList<CatalogFlow> Flows, IReadOnlyList<CatalogEntry> Entries,
    IReadOnlyList<CatalogSharedFact> Facts);
public sealed record CatalogSharedFact(string Id, string Type);
public sealed record CatalogDecisionKind(string Id, int SchemaVersion, string EvaluationMode, string DescriptionKey,
    CatalogEntryClassification? Classification, string ClassificationSource, string? Default, CatalogCondition? AppliesWhen, string? ReadinessCheck,
    IReadOnlyList<CatalogFact> Facts, IReadOnlyList<CatalogOutcome> Outcomes, CatalogDecisionPermissions Permissions,
    bool RequiresTotalCoverage, bool? ContainsPersonalData, int MaxFactsBytes, string SchemaFingerprint);
public sealed record CatalogFact(string Name, string Type, bool Nullable, string DescriptionKey,
    IReadOnlyList<CatalogAllowedValue> AllowedValues, string? ComposedFromKind, CatalogLabelSource? LabelSource, string? CatalogFactId = null);
public sealed record CatalogLabelSource(string OwnerModule, string EntityType);
public sealed record CatalogAllowedValue(string Value, string DescriptionKey);
public sealed record CatalogOutcome(string Name, string Type, bool Nullable, string DescriptionKey, CatalogLabelSource? LabelSource);
public sealed record CatalogWorkflow(string AggregateType, IReadOnlyList<string> States, IReadOnlyList<CatalogSlot> Slots,
    string? VariantDimension, CatalogWorkflowPermissions Permissions);
public sealed record CatalogSlot(string Id, string From, string To, CatalogEntryClassification Classification, string ClassificationSource,
    bool Customisable, bool ExitBlockedWhileInOverlay, string? Default, CatalogCondition? AppliesWhen, string? ReadinessCheck,
    IReadOnlyList<string> AllowedGuardKinds, IReadOnlyList<string> AllowedRoutingKinds);
public sealed record CatalogFlow(string Id, string DescriptionKey, IReadOnlyList<CatalogStep> Steps);
public sealed record CatalogStep(string AggregateType, string? Slot, string? CanonicalOnlyStateType, IReadOnlyList<string> CanonicalOnlyStates);
public sealed record CatalogCondition(string EntryOrSlotId, string? Value);
public sealed record CatalogEntry(string Id, string EntryType, CatalogEntryClassification Classification, string ClassificationSource, string DescriptionKey,
    string? SettingKey, string? Default, CatalogCondition? AppliesWhen, string? ReadinessCheck);

public sealed record CatalogDecisionPermissions(string Read, string Author, string Approve, string ReadTrace);
public sealed record CatalogWorkflowPermissions(string Read, string Author, string Approve, string BranchAuthor);
