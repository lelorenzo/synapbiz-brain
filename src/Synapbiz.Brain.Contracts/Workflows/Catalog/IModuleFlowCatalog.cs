namespace Nuvora.Workflows.Contracts.Catalog;

/// <summary>Module-owned grouping and anchors that canonical definitions cannot derive.</summary>
public interface IModuleFlowCatalog
{
    string ModuleName { get; }
    IReadOnlyList<FlowDescriptor> Flows { get; }
    IReadOnlyList<FlowEntryDescriptor> Entries { get; }
    string DescriptionKeyPrefix { get; }
}
