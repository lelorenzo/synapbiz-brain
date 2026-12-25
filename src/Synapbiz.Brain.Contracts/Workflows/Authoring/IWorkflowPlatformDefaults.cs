using System.Diagnostics.CodeAnalysis;

namespace Nuvora.Workflows.Contracts.Authoring;

/// <summary>A platform-owned overlay: the scope it fills and the content its version 1 carries.</summary>
public sealed record PlatformDefaultOverlay(WorkflowOverlayScope Scope, WorkflowOverlayContent Content);

/// <summary>Outcome of <see cref="IWorkflowPlatformDefaults.EnsureAsync"/>.</summary>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Result value, never persisted; every member is a meaningful outcome.")]
public enum PlatformDefaultEnsureResult
{
    /// <summary>The scope was empty; version 1 was installed and activated.</summary>
    Created = 1,

    /// <summary>The scope already holds an overlay (any status); nothing was written.</summary>
    AlreadyPresent = 2,
}

/// <summary>
/// System port that installs platform scaffolding into an empty overlay scope. The tenant always comes from the server
/// context. It never upgrades or replaces anything: a scope that already holds an overlay, in any status, belongs to the
/// tenant and is left untouched, so every later change to an installed default is a normal four-eyes version. It is not
/// reachable from any HTTP route and does not check authoring permissions; it is a system install, not a tenant control choice.
/// </summary>
public interface IWorkflowPlatformDefaults
{
    /// <summary>Installs <paramref name="overlay"/> as an active version 1 when its scope has no overlay; otherwise does nothing.</summary>
    Task<PlatformDefaultEnsureResult> EnsureAsync(PlatformDefaultOverlay overlay, CancellationToken cancellationToken = default);
}
