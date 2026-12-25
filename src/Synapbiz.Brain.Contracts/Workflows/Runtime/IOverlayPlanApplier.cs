namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Applies an accepted plan using only the aggregate's own canonical transition delegate.</summary>
public interface IOverlayPlanApplier
{
    ValueTask ApplyAsync(AdvancePlan plan, IOverlayParticipant participant,
        Func<string, CancellationToken, ValueTask> canonicalTransition, CancellationToken cancellationToken = default);
}
