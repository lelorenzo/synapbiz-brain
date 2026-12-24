using System.Linq.Expressions;
using Nuvora.Workflows.Contracts.History;

namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>One aggregate awaiting a decision at its current approval state.</summary>
public sealed record PendingApproval(Guid AggregateId, string OverlayCode, string RequestedBy,
    IReadOnlyList<string> Approvers, DateTimeOffset Since);

/// <summary>A database page request. Eligibility is composed from the owning module's query only; never join module schemas.</summary>
/// <param name="Skip">Number of eligible rows to skip.</param>
/// <param name="Take">Maximum rows in the page.</param>
/// <param name="ExcludedActor">Requester or earlier approver to exclude, or null when self-approval is enabled.</param>
/// <param name="Eligibility">Tenant-scoped current aggregate/pin/state eligibility; applied before counting and paging.</param>
/// <param name="OldestFirst">True for oldest pending first; false for newest pending first.</param>
public sealed record PendingApprovalPageRequest(int Skip, int Take, string? ExcludedActor,
    Expression<Func<LifecycleTransitionRecord, bool>> Eligibility, bool OldestFirst = true);

/// <summary>One page and the total eligible count, independent of the page size.</summary>
public sealed record PendingApprovalPage(IReadOnlyList<PendingApproval> Items, int TotalCount);

/// <summary>Reads tenant-scoped evidence from the owning module's persistence context.</summary>
public interface IOverlayHistoryReader<out TContext>
{
    /// <summary>The owning module context whose lifecycle history is read.</summary>
    TContext Context { get; }

    /// <summary>Reads the requester, pinned applicability and approvers of the current overlay entry.</summary>
    Task<OverlayInstance?> GetCurrentAsync(AggregateRef aggregate, CancellationToken cancellationToken = default);

    /// <summary>Lists current approval states using each aggregate's immutable pinned version.</summary>
    Task<IReadOnlyList<PendingApproval>> ListPendingAsync(string moduleName, string aggregateType, int take,
        CancellationToken cancellationToken = default);
    /// <summary>Counts and pages eligible current approvals in the owning database after actor exclusion.</summary>
    Task<PendingApprovalPage> ListPendingAsync(string moduleName, string aggregateType, PendingApprovalPageRequest request,
        CancellationToken cancellationToken = default);
}
