namespace Nuvora.Workflows.Contracts.History;

/// <summary>Append-only module-owned evidence staged in the aggregate unit of work.</summary>
public sealed class LifecycleTransitionRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string SourceModule { get; set; } = string.Empty;
    public string AggregateType { get; set; } = string.Empty;
    public Guid AggregateId { get; set; }
    public long TransitionOrdinal { get; set; }
    public string FromCanonical { get; set; } = string.Empty;
    public string ToCanonical { get; set; } = string.Empty;
    public string? FromOverlayCode { get; set; }
    public string? ToOverlayCode { get; set; }
    public string? SlotFrom { get; set; }
    public string? SlotTo { get; set; }
    public Guid? VersionId { get; set; }
    public int? Version { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? ApplicableApprovalsJson { get; set; }
    public bool SelfApproved { get; set; }
    public string Actor { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string DecisionTraceIdsJson { get; set; } = "[]";
    public Guid CorrelationId { get; set; }
    public DateTimeOffset AtUtc { get; set; }
}
