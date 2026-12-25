namespace Nuvora.Decisions.Contracts.Settings;

/// <summary>Why a person was allowed to approve a version they submitted or edited.</summary>
public enum SelfApprovalBasis
{
    /// <summary>Self-approval is not allowed: a different approver is required.</summary>
    None = 0,

    /// <summary>The workspace has fewer than two active members who can approve this kind, so four eyes are impossible (paquete 0.A1531).</summary>
    SingleApprover = 1,

    /// <summary>The tenant opted in with <see cref="DecisionTenantSettingKeys.AllowSelfApproval"/>.</summary>
    Setting = 2,
}

/// <summary>
/// Who may approve their own version of a decision kind in this workspace, decided from three inputs (paquete 0.A1531).
/// A pure value: the same record answers the approval handler, the posting-readiness probe and the version view, so they can
/// never disagree.
/// </summary>
/// <remarks>
/// <para>The matrix:</para>
/// <list type="bullet">
/// <item><description><b>Strict</b> (<see cref="RequireSecondApprover"/>): self-approval is refused always, whatever the other two inputs say.</description></item>
/// <item><description><b>Fewer than 2 approvers</b>: self-approval is allowed automatically (<see cref="SelfApprovalBasis.SingleApprover"/>), with a reason and an audit flag.</description></item>
/// <item><description><b>2 or more approvers</b>: refused, unless the tenant opted in with <c>decisions.allowSelfApproval</c> (<see cref="SelfApprovalBasis.Setting"/>, still audited).</description></item>
/// <item><description><b>Approver count unknown</b> (<c>null</c>): treated as many, because an unknown count must never open the door.</description></item>
/// </list>
/// </remarks>
/// <param name="RequireSecondApprover">The strict-mode tenant setting.</param>
/// <param name="AllowSelfApprovalSetting">The <c>decisions.allowSelfApproval</c> tenant setting.</param>
/// <param name="ApproverCount">Active company members holding the kind's approve permission, or <c>null</c> when it cannot be known.</param>
public sealed record DecisionApprovalPolicy(bool RequireSecondApprover, bool AllowSelfApprovalSetting, int? ApproverCount)
{
    /// <summary>The audit flag written with an approval that is a single approver's own.</summary>
    public const string SingleApproverFlag = "self-approved (single approver)";

    /// <summary>The number of approvers below which four eyes are impossible.</summary>
    public const int MinimumApproversForFourEyes = 2;

    /// <summary>True when the count is known and below <see cref="MinimumApproversForFourEyes"/>.</summary>
    public bool IsSingleApprover => ApproverCount is { } count && count < MinimumApproversForFourEyes;

    /// <summary>The reason a submitter or editor may approve their own version, or <see cref="SelfApprovalBasis.None"/>.</summary>
    public SelfApprovalBasis Basis
    {
        get
        {
            if (RequireSecondApprover)
            {
                return SelfApprovalBasis.None;
            }

            if (IsSingleApprover)
            {
                return SelfApprovalBasis.SingleApprover;
            }

            return AllowSelfApprovalSetting ? SelfApprovalBasis.Setting : SelfApprovalBasis.None;
        }
    }

    /// <summary>Whether a submitter or editor may approve their own version.</summary>
    public bool AllowsSelfApproval => Basis != SelfApprovalBasis.None;

    /// <summary>
    /// Strict mode with fewer than two approvers: nobody can ever approve a change, so every proposal would wait forever.
    /// Posting readiness reports it as an error.
    /// </summary>
    public bool IsDeadlocked => RequireSecondApprover && IsSingleApprover;
}

/// <summary>Reads the approval policy of one decision kind for the current tenant (paquete 0.A1531).</summary>
public interface IDecisionApprovalPolicyReader
{
    /// <summary>
    /// The settings of the current tenant plus how many active company members hold the kind's approve permission.
    /// </summary>
    /// <param name="kindKey">The decision kind, such as <c>accounting.channel_settlement</c>.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    Task<DecisionApprovalPolicy> ReadAsync(string kindKey, CancellationToken cancellationToken = default);
}
