namespace Nuvora.Workflows.Contracts.Authoring;

/// <summary>Stable 409 error codes of the module-owned approval-rules surfaces (Procurement, Sales).</summary>
public static class ApprovalRulesErrorCodes
{
    /// <summary>
    /// 409: the active routing rules were changed outside the simple threshold form, so the form cannot overwrite them.
    /// </summary>
    public const string Customized = "workflow.rules.customized";

    /// <summary>
    /// 409: an open Draft or Submitted rules version already exists; it must be approved, rejected or discarded first.
    /// </summary>
    public const string Pending = "workflow.rules.pending";
}
