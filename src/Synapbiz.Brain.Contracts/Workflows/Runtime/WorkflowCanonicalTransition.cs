namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Canonical-only progress observed after the aggregate's own transition succeeds.</summary>
public sealed record WorkflowCanonicalTransition(
    Guid TenantId,
    AggregateRef AggregateRef,
    string FromCanonical,
    string ToCanonical,
    DateTimeOffset AtUtc,
    Guid CorrelationId);

/// <summary>Canonical progress hook inside the module unit of work; the default runtime sink is inert.</summary>
public interface ICanonicalTransitionSink
{
    ValueTask OnTransitionAsync(WorkflowCanonicalTransition transition, CancellationToken cancellationToken = default);
}
