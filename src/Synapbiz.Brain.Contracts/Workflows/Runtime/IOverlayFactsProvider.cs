using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Decisions.Contracts.Tables;

namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Builds facts from the owning module's tracked aggregate in the current scope.</summary>
public interface IOverlayFactsProvider
{
    string ModuleName { get; }
    string AggregateType { get; }
    Task<IReadOnlyDictionary<string, DecisionValue>> GetFactsAsync(DecisionKindKey kind, AggregateRef aggregate,
        CancellationToken cancellationToken);
}
