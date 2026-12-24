namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Resolves tenant-scoped active or immutable pinned versions before pure planning.</summary>
public interface IWorkflowAdvanceService
{
    Task<AdvancePlan> PlanAsync(AggregateRef aggregate, OverlayParticipantSnapshot participant, AdvanceRequest request,
        CancellationToken cancellationToken = default);
}
