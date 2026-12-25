namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Persisted evidence belonging to the current overlay entry.</summary>
public sealed record OverlayInstance(string RequestedBy, IReadOnlyList<string> ApplicableApprovals, IReadOnlyList<string> Approvers);

/// <summary>Read-only input to the pure planner, independent of any persistence context.</summary>
public sealed record OverlayParticipantSnapshot(
    string CanonicalStatus,
    string? OverlayCode,
    int? PinnedVersion,
    Guid? BranchId,
    string? VariantKey,
    Guid? WorkflowVersionId = null,
    OverlayInstance? Instance = null);

/// <summary>The owning aggregate applies overlay changes and retains its own domain checks.</summary>
public interface IOverlayParticipant
{
    string CanonicalStatus { get; }
    string? OverlayStateCode { get; }
    int? WorkflowVersion { get; }
    Guid? WorkflowVersionId { get; }
    Guid? BranchId { get; }
    string? VariantKey { get; }

    void EnterOverlay(string overlayCode, Guid workflowVersionId, int workflowVersion);
    void MoveOverlay(string overlayCode);
    void ClearOverlay();
}
