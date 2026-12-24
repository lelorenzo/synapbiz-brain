using Nuvora.Decisions.Contracts.Kinds;

namespace Nuvora.Decisions.Contracts.Administration;

/// <summary>
/// The kernel operations a host module needs to drive its own decision kind without referencing the kernel assembly
/// (AT-DEC-03): a system activation and a proposal of one row as a Draft. The four-eyes approval
/// stays with the decisions panel; nothing here submits or approves.
/// </summary>
public interface IDecisionRulesetAdministration
{
    /// <summary>The version that is Active for <paramref name="kind"/> in the current tenant, or null when there is none.</summary>
    Task<ActiveDecisionVersion?> GetActiveVersionAsync(DecisionKindKey kind, CancellationToken ct = default);

    /// <summary>
    /// Activates a system version, validated exactly as a submission is. With an expected Active id, a platform default
    /// can supersede that version only while it is also a platform default and no authored version has been activated.
    /// Without an expected id, an existing Active version makes this a no-op.
    /// </summary>
    Task<SystemActivationResult> ActivateSystemVersionAsync(SystemActivationRequest request, CancellationToken ct = default);

    /// <summary>
    /// Adds <paramref name="proposal"/> to the open Draft of the kind (creating one from the Active version when none
    /// is open). Never submits or approves.
    /// </summary>
    Task<DraftProposalResult> ProposeRowAsync(DraftRowProposal proposal, CancellationToken ct = default);
}
