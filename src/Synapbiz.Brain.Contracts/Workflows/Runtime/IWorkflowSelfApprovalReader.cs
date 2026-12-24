namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>Reads the tenant's audited workflow self-approval switch (workflow.allowSelfApproval); read-only.</summary>
public interface IWorkflowSelfApprovalReader
{
    /// <summary>Whether the current tenant lets the requester or an earlier approver also decide an approval.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default);
}
