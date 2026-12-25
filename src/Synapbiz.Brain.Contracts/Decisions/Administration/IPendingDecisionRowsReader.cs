using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Decisions.Contracts.Tables;

namespace Nuvora.Decisions.Contracts.Administration;

/// <summary>Added or changed rows in the tenant's open version, compared with the active table.</summary>
public sealed record PendingDecisionRows(
    Guid VersionId, int Number, DateTimeOffset CreatedAtUtc, string Status, IReadOnlyList<Row> Rows);

/// <summary>Read-only view of pending changes for a decision kind.</summary>
public interface IPendingDecisionRowsReader
{
    /// <summary>Returns null when there is no draft or submitted version.</summary>
    Task<PendingDecisionRows?> GetPendingAsync(DecisionKindKey kind, CancellationToken cancellationToken = default);
}
