namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Applies a plan in its owning module context, with an independent audit boundary for guard denials.</summary>
public interface IOverlayPlanApplier<out TContext>
{
    TContext Context { get; }
    ValueTask ApplyAsync(AggregateRef aggregate, AdvancePlan plan, IOverlayParticipant participant,
        Func<string, CancellationToken, ValueTask> canonicalTransition, CancellationToken cancellationToken = default);
}
