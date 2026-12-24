using FluentAssertions;
using Nuvora.Workflows.Contracts.Catalog;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Engine.Catalog;

namespace Nuvora.UnitTests.Workflows.Catalog;

public sealed class SlotClassifierTests
{
    [Fact] public void Derive_BlockedEdge_IsFixed() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Cancel).Classification.Should().Be(CatalogEntryClassification.Fixed);
    [Fact] public void Derive_EdgeNeitherInsertionNorBlocked_IsFixed() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Finish).Classification.Should().Be(CatalogEntryClassification.Fixed);
    [Fact] public void Derive_OptionalInsertionPoint_IsOptionalOff() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Confirm).Classification.Should().Be(CatalogEntryClassification.OptionalOff);
    [Fact] public void Derive_RequiredInsertionPoint_IsRefusedUntilTheEngineEnforcesRequired() => FluentActions.Invoking(() => SlotClassifier.Derive(new ProbeDefinition(required: true), ProbeDefinition.Confirm)).Should().Throw<InvalidOperationException>().WithMessage("*Required*");
    [Fact] public void Derive_DeclaredPlatformDefaultOverlay_IsDefaultOverridable() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Confirm, typeof(ProbeDefinition)).Classification.Should().Be(CatalogEntryClassification.DefaultOverridable);
    [Fact] public void Derive_DefaultOverridableOnNonInsertionEdge_Throws() => FluentActions.Invoking(() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Finish, typeof(ProbeDefinition))).Should().Throw<InvalidOperationException>().WithMessage("*insertion*");
    [Fact] public void Derive_AllowedKinds_SetTheCustomisableFlag() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Confirm).Customisable.Should().BeTrue();
    [Fact] public void Derive_GuardKindsAlsoSetCustomisable() => SlotClassifier.Derive(new ProbeDefinition(guardOnly: true), ProbeDefinition.Confirm).Customisable.Should().BeTrue();
    [Fact] public void Derive_BlockedEdge_IsNotCustomisable() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Cancel).Customisable.Should().BeFalse();
    [Fact] public void Derive_ExitBlockedFlag_IsPreserved() => SlotClassifier.Derive(new ProbeDefinition(), ProbeDefinition.Confirm).ExitBlockedWhileInOverlay.Should().BeTrue();
    [Fact] public void Derive_SlotNotInGraph_Throws() => FluentActions.Invoking(() => SlotClassifier.Derive(new ProbeDefinition(), new("Lost", "Unknown"))).Should().Throw<InvalidOperationException>().WithMessage("*Lost*Unknown*");
}

internal sealed class ProbeDefinition(bool required = false, bool guardOnly = false) : IWorkflowCanonicalDefinition
{
    public static readonly CanonicalSlot Confirm = new("Draft", "Confirmed");
    public static readonly CanonicalSlot Cancel = new("Draft", "Cancelled");
    public static readonly CanonicalSlot Finish = new("Confirmed", "Done");
    public string ModuleName => "probe";
    public string AggregateType => "order";
    public IReadOnlyList<string> CanonicalStates => ["Draft", "Confirmed", "Cancelled", "Done"];
    public IReadOnlyList<CanonicalSlot> Transitions => [Confirm, Cancel, Finish];
    public IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints => [new(Confirm, required)];
    public IReadOnlySet<CanonicalSlot> OverlayInjectionBlocked => new HashSet<CanonicalSlot> { Cancel };
    public IReadOnlySet<CanonicalSlot> ExitBlockedWhileInOverlay => new HashSet<CanonicalSlot> { Confirm };
    public string? VariantDimension => null;
    public WorkflowPermissions Permissions => new("read", "author", "approve", "branch");
    public IReadOnlyDictionary<CanonicalSlot,IReadOnlySet<string>> AllowedGuardKinds => guardOnly ? new Dictionary<CanonicalSlot,IReadOnlySet<string>> { [Confirm] = new HashSet<string> { "probe.routing" } } : new Dictionary<CanonicalSlot,IReadOnlySet<string>>();
    public IReadOnlyDictionary<CanonicalSlot,IReadOnlySet<string>> AllowedRoutingKinds => guardOnly ? new Dictionary<CanonicalSlot,IReadOnlySet<string>>() : new Dictionary<CanonicalSlot,IReadOnlySet<string>> { [Confirm] = new HashSet<string> { "probe.routing" } };
}
