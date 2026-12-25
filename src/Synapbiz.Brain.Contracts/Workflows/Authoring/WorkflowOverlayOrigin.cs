using System.Diagnostics.CodeAnalysis;

namespace Nuvora.Workflows.Contracts.Authoring;

/// <summary>Where an overlay version came from. Values are persisted as integers and are append-only: never renumber.</summary>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Persisted ordinals are pinned from 1; zero deliberately represents an uninitialized, invalid value.")]
public enum WorkflowOverlayOrigin
{
    /// <summary>Written by a tenant user through the four-eyes authoring path (the default for every row that predates origins).</summary>
    Authored = 1,

    /// <summary>Installed by the platform into an empty scope through <see cref="IWorkflowPlatformDefaults"/>.</summary>
    PlatformDefault = 2,
}
