using FluentAssertions;
using Nuvora.Decisions.Contracts.Settings;

namespace Synapbiz.Brain.Engine.Tests.Decisions;

/// <summary>
/// The self-approval matrix of <see cref="DecisionApprovalPolicy"/>. The value arrived with the 0.9.0 re-import of the
/// decision contracts; a host reads its three inputs, and this is the only place the rule itself is decided.
/// </summary>
public sealed class DecisionApprovalPolicyTests
{
    [Theory]
    [InlineData(false, false, 0, SelfApprovalBasis.SingleApprover, false)]
    [InlineData(false, false, 1, SelfApprovalBasis.SingleApprover, false)]
    [InlineData(false, false, 2, SelfApprovalBasis.None, false)]
    [InlineData(false, true, 1, SelfApprovalBasis.SingleApprover, false)]
    [InlineData(false, true, 2, SelfApprovalBasis.Setting, false)]
    [InlineData(true, false, 0, SelfApprovalBasis.None, true)]
    [InlineData(true, false, 1, SelfApprovalBasis.None, true)]
    [InlineData(true, false, 2, SelfApprovalBasis.None, false)]
    [InlineData(true, true, 1, SelfApprovalBasis.None, true)]
    [InlineData(true, true, 3, SelfApprovalBasis.None, false)]
    public void Matrix_StrictModeApproverCountAndOptIn_DecideTheBasis(
        bool requireSecondApprover, bool allowSelfApprovalSetting, int approverCount, SelfApprovalBasis expectedBasis, bool expectedDeadlock)
    {
        var policy = new DecisionApprovalPolicy(requireSecondApprover, allowSelfApprovalSetting, approverCount);

        policy.Basis.Should().Be(expectedBasis);
        policy.AllowsSelfApproval.Should().Be(expectedBasis != SelfApprovalBasis.None);
        policy.IsDeadlocked.Should().Be(expectedDeadlock);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void UnknownApproverCount_IsTreatedAsMany_SoItNeverOpensTheDoorNorDeadlocks(bool requireSecondApprover, bool allowSelfApprovalSetting)
    {
        var policy = new DecisionApprovalPolicy(requireSecondApprover, allowSelfApprovalSetting, ApproverCount: null);

        policy.IsSingleApprover.Should().BeFalse();
        policy.AllowsSelfApproval.Should().BeFalse();
        policy.IsDeadlocked.Should().BeFalse();
    }

    [Fact]
    public void UnknownApproverCount_WithTheOptIn_IsAllowedByTheSettingAlone()
    {
        var policy = new DecisionApprovalPolicy(RequireSecondApprover: false, AllowSelfApprovalSetting: true, ApproverCount: null);

        policy.Basis.Should().Be(SelfApprovalBasis.Setting);
    }

    [Fact]
    public void FourEyes_NeedAtLeastTwoApprovers()
    {
        DecisionApprovalPolicy.MinimumApproversForFourEyes.Should().Be(2);
        new DecisionApprovalPolicy(false, false, DecisionApprovalPolicy.MinimumApproversForFourEyes - 1).IsSingleApprover.Should().BeTrue();
        new DecisionApprovalPolicy(false, false, DecisionApprovalPolicy.MinimumApproversForFourEyes).IsSingleApprover.Should().BeFalse();
    }
}
