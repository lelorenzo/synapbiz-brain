using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Contracts.Authoring;

/// <summary>Active content and provenance of one exact tenant-owned overlay scope.</summary>
public sealed record WorkflowOverlayScopeState(Guid VersionId, WorkflowOverlayOrigin Origin, IReadOnlyList<OverlayStateDefinition> States);

/// <summary>Module-owned read surfaces consume this port instead of querying another module's schema.</summary>
public interface IWorkflowOverlayScopeReader
{
    /// <summary>Reads the active version of the exact scope in the current tenant, or null if none exists.</summary>
    Task<WorkflowOverlayScopeState?> GetActiveAsync(WorkflowOverlayScope scope, CancellationToken cancellationToken = default);
}
