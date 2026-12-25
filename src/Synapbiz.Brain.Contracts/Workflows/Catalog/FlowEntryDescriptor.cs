namespace Nuvora.Workflows.Contracts.Catalog;

/// <summary>A typed implementation anchor or a public constant on that type; never a free-text type name.</summary>
public sealed record FlowDefaultReference(Type DeclaringType, string? MemberName = null);

/// <summary>A declared entry or derived slot and its optional activating value.</summary>
public sealed record FlowCondition(string EntryOrSlotId, string? Value = null);

/// <summary>A declared classification, backed by code rather than a second hand-maintained vocabulary.</summary>
public sealed record FlowEntryDescriptor(string Id, FlowEntryType EntryType, CatalogEntryClassification Classification,
    string DescriptionKey, string? SettingKey = null, FlowDefaultReference? DefaultRef = null,
    FlowCondition? AppliesWhen = null, string? ReadinessCheck = null);
