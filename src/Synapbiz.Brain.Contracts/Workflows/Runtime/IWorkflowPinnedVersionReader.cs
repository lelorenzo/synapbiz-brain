using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Reads the tenant's immutable overlay version an aggregate is pinned to (Active or Superseded only).</summary>
public interface IWorkflowPinnedVersionReader
{
    /// <summary>
    /// The overlay version <paramref name="workflowVersionId"/> names, or null when the id is empty or unknown, the version
    /// is not Active or Superseded (a draft or a rejected version is never pinned), or it belongs to another tenant.
    /// </summary>
    /// <param name="workflowVersionId">The id the aggregate stored when it entered the overlay.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<OverlayDefinition?> GetAsync(Guid workflowVersionId, CancellationToken cancellationToken = default);
}
