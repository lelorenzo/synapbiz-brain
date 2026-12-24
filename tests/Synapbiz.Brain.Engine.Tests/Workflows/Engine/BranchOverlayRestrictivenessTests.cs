using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Contracts.Runtime;
using Nuvora.Workflows.Engine.Planning;
using Nuvora.Workflows.Engine.Validation;

namespace Nuvora.UnitTests.Workflows.Engine;

public sealed class BranchOverlayRestrictivenessTests
{
    [Fact]
    public void BranchAppendsComplianceReviewToStageOnlyTenant()
    {
        var tenant = OverlayFixtures.Overlay();
        Valid(tenant, Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.State("compliance-review")] });
    }

    [Fact]
    public void BranchRemovesLegalReview() => Refused(Tenant(), Branch(Tenant()) with { States = [OverlayFixtures.Approval()] }, "legal-review");

    [Fact]
    public void EqualCountReorderOfTenantStagesIsRefused()
    {
        var tenant = OverlayFixtures.Overlay() with { States = [OverlayFixtures.State("intake"), OverlayFixtures.State()] };
        Refused(tenant, Branch(tenant) with { States = [tenant.States[1], tenant.States[0]] }, "legal-review");
    }

    [Fact]
    public void EqualCountRemovalAndReplacementIsRefused()
    {
        var tenant = Tenant();
        Refused(tenant, Branch(tenant) with { States = [OverlayFixtures.State("compliance-review"), tenant.States[1]] }, "legal-review");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fixture.additional_guard")]
    public void ExistingGuardCannotBeDroppedOrChanged(string? guard)
    {
        var tenant = Tenant();
        Refused(tenant, Branch(tenant) with { States = [tenant.States[0] with { EntryGuardKind = guard }, tenant.States[1]] }, "legal-review");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fixture.other.approve")]
    public void ExistingPermissionCannotBeDroppedOrChanged(string? permission)
    {
        var tenant = Tenant();
        Refused(tenant, Branch(tenant) with { States = [tenant.States[0], tenant.States[1] with { RequiredPermission = permission }] }, "cfo-approval");
    }

    [Fact]
    public void ApprovalCannotBecomeStage()
    {
        var tenant = Tenant();
        Refused(tenant, Branch(tenant) with { States = [tenant.States[0], tenant.States[1] with { Kind = OverlayStateKind.Stage }] }, "cfo-approval");
    }

    [Fact]
    public void RoutedStageCannotBecomeSkippableApproval()
    {
        var tenant = Tenant() with { RoutingKind = "fixture.order_routing" };
        Refused(tenant, Branch(tenant) with { States = [tenant.States[0] with { Kind = OverlayStateKind.Approval }, tenant.States[1]] }, "legal-review");
    }

    [Fact]
    public void RetainedStageAndRoutingAreAccepted()
    {
        var tenant = Tenant() with { RoutingKind = "fixture.order_routing" };
        Valid(tenant, Branch(tenant));
    }

    [Fact]
    public void UnroutedStageCanBecomeMandatoryApproval()
    {
        var tenant = OverlayFixtures.Overlay();
        Valid(tenant, Branch(tenant) with { States = [tenant.States[0] with { Kind = OverlayStateKind.Approval, RequiredPermission = "fixture.review" }] });
    }

    [Fact]
    public void NewlyRoutedStageCannotBecomeSkippableApproval()
    {
        var tenant = OverlayFixtures.Overlay() with { States = [OverlayFixtures.State() with { EntryGuardKind = "fixture.order_guard" }] };
        var branch = Branch(tenant) with
        {
            RoutingKind = "fixture.order_routing",
            States = [tenant.States[0] with { Kind = OverlayStateKind.Approval }, OverlayFixtures.Approval()],
        };
        Refused(tenant, branch, "legal-review");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("fixture.order_guard", null)]
    [InlineData(null, "fixture.review")]
    public void NewRoutingCannotBypassRetainedMandatoryStageWithEmptyApplicability(string? guard, string? permission)
    {
        var tenant = OverlayFixtures.Overlay() with
        {
            States = [OverlayFixtures.State() with { EntryGuardKind = guard, RequiredPermission = permission }],
        };
        var branch = Branch(tenant) with
        {
            RoutingKind = "fixture.order_routing",
            States = [.. tenant.States, OverlayFixtures.Approval()],
        };
        var definition = new OverlayFixtures.Definition();
        var participant = new OverlayParticipantSnapshot("Draft", null, null, branch.BranchId, null);
        var request = new AdvanceRequest(AdvanceAction.Advance, AdvanceOrigin.Operator, "Confirmed");

        // Empty routing retains the tenant Stage on entry; authoring must still refuse the added routing.
        var plan = OverlayPlanner.Plan(definition, branch, null, participant, request, new HashSet<string>());
        plan.Should().BeOfType<EnterOverlay>().Which.OverlayCode.Should().Be("legal-review");
        Refused(tenant, branch, "legal-review");
    }

    [Fact]
    public void BranchMayAddApprovalWithoutIntroducingRouting()
    {
        var tenant = OverlayFixtures.Overlay() with
        { States = [OverlayFixtures.State() with { EntryGuardKind = "fixture.order_guard" }] };
        var branch = Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.Approval()] };
        Valid(tenant, branch);
        var participant = new OverlayParticipantSnapshot("Draft", null, null, branch.BranchId, null);
        var request = new AdvanceRequest(AdvanceAction.Advance, AdvanceOrigin.Operator, "Confirmed");
        OverlayPlanner.Plan(new OverlayFixtures.Definition(), branch, null, participant, request)
            .Should().BeOfType<EnterOverlay>().Which.OverlayCode.Should().Be("legal-review");
    }

    [Fact]
    public void RetainedCfoApprovalCanBeSplitWithAnAdditionalConsecutiveApproval()
    {
        var tenant = Tenant();
        Valid(tenant, Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.Approval("cfo-approval-final")] });
    }

    [Fact]
    public void UnchangedControlsAreAccepted() => Valid(Tenant(), Branch(Tenant()));

    [Fact]
    public void AddingPreviouslyAbsentGuardAndPermissionIsAccepted()
    {
        var tenant = OverlayFixtures.Overlay();
        Valid(tenant, Branch(tenant) with { States = [tenant.States[0] with { EntryGuardKind = "fixture.order_guard", RequiredPermission = "fixture.review" }] });
    }

    [Fact]
    public void SequentialCannotBecomeFreeAndSkipGuardedStage()
    {
        var tenant = Tenant() with { States = [OverlayFixtures.State("intake"), .. Tenant().States] };
        Refused(tenant, Branch(tenant) with { MovementPolicy = MovementPolicy.Free }, "intake");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fixture.additional_routing")]
    public void ExistingRoutingReferenceMustBePreserved(string? routing)
    {
        var tenant = Tenant() with { RoutingKind = "fixture.order_routing" };
        Refused(tenant, Branch(tenant) with { RoutingKind = routing }, "legal-review");
    }

    [Fact]
    public void NewRoutingCannotOmitPreviouslyUnconditionalApproval()
    {
        var tenant = Tenant();
        Refused(tenant, Branch(tenant) with { RoutingKind = "fixture.order_routing" }, "cfo-approval");
    }

    [Fact]
    public void NewFreeExitCannotBypassExistingExitGuard()
    {
        var tenant = FreeTenant();
        Refused(tenant, Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.State("compliance-review")] }, "compliance-review");
    }

    [Fact]
    public void EnablingFreeExitCannotBypassExistingExitGuard()
    {
        var tenant = FreeTenant();
        Refused(tenant, Branch(tenant) with { States = [tenant.States[0] with { CanExit = true }, tenant.States[1]] }, "intake");
    }

    [Fact]
    public void NewFreeExitCannotBypassExistingExitPermission()
    {
        var tenant = FreeTenant() with { States = [FreeTenant().States[0], FreeTenant().States[1] with { RequiredPermission = "fixture.review" }] };
        Refused(tenant, Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.State("compliance-review") with { EntryGuardKind = "fixture.order_guard" }] }, "compliance-review");
    }

    [Fact]
    public void NewFreeExitWithPreservedControlsIsAccepted()
    {
        var tenant = FreeTenant();
        Valid(tenant, Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.State("compliance-review") with { EntryGuardKind = "fixture.order_guard" }] });
    }

    [Fact]
    public void NewFreeStageWithExitDisabledIsAccepted()
    {
        var tenant = FreeTenant();
        Valid(tenant, Branch(tenant) with { States = [.. tenant.States, OverlayFixtures.State("compliance-review") with { CanExit = false }] });
    }

    [Fact]
    public void FreeCanBecomeSequentialWhilePreservingControls()
    {
        var tenant = FreeTenant();
        Valid(tenant, Branch(tenant) with { MovementPolicy = MovementPolicy.Sequential });
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("module")]
    [InlineData("aggregate")]
    [InlineData("slot")]
    [InlineData("variant")]
    public void BaselineFromDifferentScopeCannotProveRestrictiveness(string field)
    {
        var tenant = Tenant();
        var other = field switch
        {
            "tenant" => tenant with { TenantId = Guid.Parse("62662626-0000-0000-0000-000000000002") },
            "module" => tenant with { Module = "other" },
            "aggregate" => tenant with { AggregateType = "other" },
            "slot" => tenant with { Slot = new("Draft", "Cancelled") },
            "variant" => tenant with { VariantKey = "other" },
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
        Refused(other, Branch(tenant), "legal-review");
    }

    private static OverlayDefinition Tenant() => OverlayFixtures.Overlay() with
    { States = [OverlayFixtures.State() with { EntryGuardKind = "fixture.order_guard" }, OverlayFixtures.Approval()] };
    private static OverlayDefinition FreeTenant() => OverlayFixtures.Overlay() with
    { MovementPolicy = MovementPolicy.Free, States = [OverlayFixtures.State("intake") with { CanExit = false }, OverlayFixtures.State() with { EntryGuardKind = "fixture.order_guard" }] };
    private static OverlayDefinition Branch(OverlayDefinition tenant) => tenant with { BranchId = Guid.Parse("62662626-0000-0000-0000-000000000003") };
    private static void Valid(OverlayDefinition tenant, OverlayDefinition branch) =>
        OverlayDefinitionValidator.Validate(new OverlayFixtures.Definition(), branch, tenant).Errors.Should().BeEmpty();
    private static void Refused(OverlayDefinition tenant, OverlayDefinition branch, string state)
    {
        var result = OverlayDefinitionValidator.Validate(new OverlayFixtures.Definition(), branch, tenant);
        result.Errors.Should().Contain(error => error.Code == "workflow.overlay.branch_not_restrictive" && error.StateCode == state,
            $"branch must preserve tenant control '{state}'");
    }
}
