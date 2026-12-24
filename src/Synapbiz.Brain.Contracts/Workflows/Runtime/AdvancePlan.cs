using Nuvora.Decisions.Contracts.Evaluation;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>The owning module and aggregate identity; contains no overlay position.</summary>
public sealed record AggregateRef(string Module, string AggregateType, Guid Id);

/// <summary>The trusted caller's requested workflow operation.</summary>
public enum AdvanceAction
{
    Advance = 0,
    Move = 1,
    Approve = 2,
    Reject = 3,
}

/// <summary>Set by trusted command code, never bound from an API request body.</summary>
public enum AdvanceOrigin
{
    Operator = 0,
    System = 1,
}

/// <summary>An explicit target for a canonical advance or an in-slot movement.</summary>
public sealed record AdvanceRequest(
    AdvanceAction Action,
    AdvanceOrigin Origin,
    string? TargetCanonical = null,
    string? TargetOverlayCode = null)
{
    /// <summary>On overlay entry, use every configured approval without evaluating its routing decision.</summary>
    public bool RequireConfiguredApprovals { get; init; }
}

/// <summary>Planner result with construction restricted to this assembly and seven sealed public cases.</summary>
public abstract class AdvancePlan
{
    private protected AdvancePlan() { }
    public IReadOnlyList<DecisionTrace> DecisionTraces { get; init; } = [];
    public IReadOnlyList<string>? ApplicableApprovals { get; init; }
    public string? Action { get; init; }
    public bool SelfApproved { get; init; }
    public string? Reason { get; init; }
}

/// <summary>Enter a slot and pin the selected overlay version.</summary>
public sealed class EnterOverlay(CanonicalSlot slot, string overlayCode, int workflowVersion, Guid workflowVersionId = default) : AdvancePlan
{
    public CanonicalSlot Slot { get; } = slot;
    public string OverlayCode { get; } = overlayCode;
    public int WorkflowVersion { get; } = workflowVersion;
    public Guid WorkflowVersionId { get; } = workflowVersionId;
}

/// <summary>Move inside the pinned slot without changing the canonical state.</summary>
public sealed class MoveOverlay(CanonicalSlot slot, string overlayCode, int workflowVersion) : AdvancePlan
{
    public CanonicalSlot Slot { get; } = slot;
    public string OverlayCode { get; } = overlayCode;
    public int WorkflowVersion { get; } = workflowVersion;
}

/// <summary>Ask the aggregate to complete the slot's canonical transition.</summary>
public sealed class ExitToCanonical(string fromCanonical, string toCanonical) : AdvancePlan
{
    public string FromCanonical { get; } = fromCanonical;
    public string ToCanonical { get; } = toCanonical;
}

/// <summary>Ask the aggregate to take a permitted sibling transition and leave its overlay.</summary>
public sealed class SiblingExit(string fromCanonical, string toCanonical) : AdvancePlan
{
    public string FromCanonical { get; } = fromCanonical;
    public string ToCanonical { get; } = toCanonical;
}

/// <summary>Ask the aggregate to take its canonical transition without entering an overlay.</summary>
public sealed class DirectCanonical(string fromCanonical, string toCanonical) : AdvancePlan
{
    public string FromCanonical { get; } = fromCanonical;
    public string ToCanonical { get; } = toCanonical;
}

/// <summary>Leave a rejected approval in its original canonical state without a domain transition.</summary>
public sealed class ReturnToCanonical(CanonicalSlot slot) : AdvancePlan
{
    public CanonicalSlot Slot { get; } = slot;
}

/// <summary>A refusal carrying a stable workflow error code.</summary>
public sealed class Refused(string code) : AdvancePlan
{
    public string Code { get; } = code;
    public string? ReasonCode { get; init; }
    public Guid? TraceId { get; init; }
    public DecisionTrace? DeniedTrace { get; init; }
}
