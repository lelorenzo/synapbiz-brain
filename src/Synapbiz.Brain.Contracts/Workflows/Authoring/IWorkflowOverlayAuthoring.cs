using System.ComponentModel.DataAnnotations;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Contracts.Authoring;

/// <summary>Authoring scope; the tenant and actor always come from the authenticated server context.</summary>
public sealed record WorkflowOverlayScope(string Module, string AggregateType, CanonicalSlot Slot, Guid? BranchId = null, string? VariantKey = null);

/// <summary>Editable content without tenant, scope, lifecycle or audit fields.</summary>
public sealed record WorkflowOverlayContent(MovementPolicy MovementPolicy, IReadOnlyList<OverlayStateDefinition> States, string? RoutingKind = null);

/// <summary>Immutable authoring snapshot returned after the same commands used by the workflow API.</summary>
public sealed record WorkflowOverlayVersionView(Guid Id, Guid OverlayId, int Number, string Status, string ContentJson,
    string? ContentHash, string EditorsJson, string? SubmittedBy, string? ApprovedBy, bool SelfApproved,
    string? ValidationReportJson, string? DiffJson, string? Reason);

/// <summary>Module-owned authoring surfaces use this port; permission, validation and four-eyes rules are shared.</summary>
public interface IWorkflowOverlayAuthoring
{
    Task<WorkflowOverlayVersionView> CreateDraftAsync(WorkflowOverlayScope scope, Guid? sourceVersionId = null, CancellationToken cancellationToken = default);
    Task<WorkflowOverlayVersionView> UpdateDraftAsync(Guid versionId, WorkflowOverlayContent content, CancellationToken cancellationToken = default);
    Task<WorkflowOverlayVersionView> SubmitAsync(Guid versionId, CancellationToken cancellationToken = default);
}

/// <summary>Overlay identity and its immutable version history.</summary>
public sealed record WorkflowOverlayView(Guid Id, WorkflowOverlayScope Scope, bool IsActive, IReadOnlyList<WorkflowOverlayVersionView> Versions);

/// <summary>Allowed decision kinds at a canonical slot.</summary>
public sealed record WorkflowAllowedKinds(CanonicalSlot Slot, IReadOnlyList<string> Kinds);

/// <summary>Canonical vocabulary and permission descriptor suitable for an authoring client.</summary>
public sealed record WorkflowDefinitionView(string Module, string AggregateType, IReadOnlyList<string> CanonicalStates,
    IReadOnlyList<CanonicalSlot> Transitions, IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints,
    string? VariantDimension, WorkflowPermissions Permissions, IReadOnlyList<WorkflowAllowedKinds> AllowedGuardKinds,
    IReadOnlyList<WorkflowAllowedKinds> AllowedRoutingKinds);

/// <summary>Starts a draft in a scope whose tenant and actor are supplied by the authenticated server context.</summary>
public sealed record CreateWorkflowOverlayRequest([Required] WorkflowOverlayScope Scope, Guid? SourceVersionId = null);
/// <summary>Starts another draft, optionally copied from a version of the same overlay.</summary>
public sealed record CreateWorkflowVersionRequest(Guid? SourceVersionId = null);
/// <summary>Review reason and optional activation instant; future activation is refused.</summary>
public sealed record ReviewWorkflowVersionRequest([Required] string Reason, DateTimeOffset? EffectiveFrom = null);
/// <summary>The explicit tenant opt-in to allow self-approval of workflow control changes.</summary>
public sealed record WorkflowSelfApprovalRequest([Required] bool? Enabled);
