using System.Diagnostics.CodeAnalysis;
namespace Nuvora.Workflows.Contracts.Catalog;

/// <summary>Closed owner-approved taxonomy; zero deliberately identifies an invalid descriptor.</summary>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Append-only contract ordinals start at one, as WorkflowOverlayOrigin; zero is deliberately invalid.")]
public enum CatalogEntryClassification
{
    Fixed = 1,
    DefaultOverridable = 2,
    OptionalOff = 3,
    TenantMustDefine = 4,
}

/// <summary>Non-slot entries; toggles are settings, never a separate vocabulary.</summary>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Append-only contract ordinals start at one; zero is deliberately invalid.")]
public enum FlowEntryType
{
    Setting = 1,
    DecisionKind = 2,
    Behaviour = 3,
    Setup = 4,
}
