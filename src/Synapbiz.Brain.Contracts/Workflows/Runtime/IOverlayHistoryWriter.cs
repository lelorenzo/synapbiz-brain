namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Trusted command metadata recorded alongside a successful application.</summary>
public sealed record LifecycleTransitionContext(string Actor, AdvanceOrigin Origin, Guid CorrelationId,
    string? Reason = null, IReadOnlyList<Guid>? DecisionTraceIds = null)
{
    public string? Action { get; init; }
    public bool SelfApproved { get; init; }
    public IReadOnlyList<string>? ApplicableApprovals { get; init; }
}

/// <summary>Stages history and local events in the caller's context; never commits the unit of work.</summary>
public interface IOverlayHistoryWriter<out TContext>
{
    /// <summary>The owning module context on which evidence is staged.</summary>
    TContext Context { get; }

    ValueTask RecordAsync(AggregateRef aggregate, OverlayParticipantSnapshot before, IOverlayParticipant after,
        AdvancePlan plan, LifecycleTransitionContext metadata, CancellationToken cancellationToken = default);
}
