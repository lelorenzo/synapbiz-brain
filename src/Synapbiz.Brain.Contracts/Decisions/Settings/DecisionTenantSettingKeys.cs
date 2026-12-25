namespace Nuvora.Decisions.Contracts.Settings;

/// <summary>Keys of the tenant settings the decision engine owns, readable by host modules.</summary>
public static class DecisionTenantSettingKeys
{
    /// <summary>The tenant setting that lets the submitter or an editor approve their own version.</summary>
    public const string AllowSelfApproval = "decisions.allowSelfApproval";

    /// <summary>
    /// The tenant setting that turns the four-eyes rule into a hard rule (paquete 0.A1531): while it is on, nobody approves
    /// a version they submitted or edited, even in a workspace with a single approver and even with
    /// <see cref="AllowSelfApproval"/> on. Off by default.
    /// </summary>
    public const string RequireSecondApprover = "decisions.requireSecondApprover";
}
