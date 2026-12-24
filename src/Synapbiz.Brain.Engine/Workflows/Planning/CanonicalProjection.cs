using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Contracts.Runtime;

namespace Nuvora.Workflows.Engine.Planning;

/// <summary>Pure canonical view of a supplied overlay position; performs no version lookup.</summary>
public static class CanonicalProjection
{
    /// <summary>Unknown overlay codes still project to the supplied pinned slot's from-state.</summary>
    public static string Project(OverlayParticipantSnapshot participant, OverlayDefinition? pinnedOverlay) =>
        CanonicalProjectionRule.Project(participant, pinnedOverlay);
}

internal static class CanonicalProjectionRule
{
    internal static string Project(OverlayParticipantSnapshot participant, OverlayDefinition? pinnedOverlay) =>
        participant.OverlayCode is not null && pinnedOverlay is not null ? pinnedOverlay.Slot.From : participant.CanonicalStatus;
}
