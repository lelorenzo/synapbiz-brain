using Nuvora.Workflows.Contracts.Definitions;
namespace Nuvora.Workflows.Contracts.Catalog;

/// <summary>A module's named flow; steps retain business sequence.</summary>
public sealed record FlowDescriptor(string Id, string DescriptionKey, IReadOnlyList<FlowStepDescriptor> Steps);

/// <summary>Reference to a canonical definition or, only without one, a closed canonical-only status enum.</summary>
public sealed record FlowStepDescriptor(string AggregateType, CanonicalSlot? Slot = null, Type? CanonicalOnlyStateType = null);
