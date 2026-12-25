using FluentAssertions;
using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Decisions.Contracts.Validation;
using Nuvora.Workflows.Contracts.Catalog;
using Nuvora.Workflows.Contracts.Definitions;
using Nuvora.Workflows.Engine.Catalog;

namespace Nuvora.UnitTests.Workflows.Catalog;

public sealed class FlowCatalogBuilderTests
{
    [Fact]
    public void Build_IsIndependentOfRegistrationOrder()
    {
        var kinds = new IDecisionKindDeclaration[] { new ProbeKind("probe.routing", ["Z", "A"]), new ProbeKind("other.route") };
        var modules = new IModuleFlowCatalog[] { new ProbeCatalog(), new ProbeCatalog("other") };
        var first = FlowCatalogYamlWriter.Write(FlowCatalogBuilder.Build([new ProbeDefinition()], kinds, modules));
        var second = FlowCatalogYamlWriter.Write(FlowCatalogBuilder.Build([new ProbeDefinition()], kinds.Reverse(), modules.Reverse()));
        first.Should().Be(second);
        first.IndexOf("other", StringComparison.Ordinal).Should().BeLessThan(first.IndexOf("probe", StringComparison.Ordinal));
        first.Should().Be(FlowCatalogYamlWriter.Write(FlowCatalogBuilder.Build([new ProbeDefinition()], [new ProbeKind("probe.routing", ["A", "Z"]), new ProbeKind("other.route")], modules)));
    }
    [Fact] public void Build_DanglingRoutingKind_Throws() => FluentActions.Invoking(() => FlowCatalogBuilder.Build([new ProbeDefinition()], [], [])).Should().Throw<InvalidOperationException>().WithMessage("*probe.routing*");
    [Fact] public void Build_FlowStepWithoutDefinition_Throws() => Reject(new ProbeCatalog(flows: [new("bad", "flows.probe.bad", [new("missing")])]), "*missing*");
    [Fact] public void Build_CanonicalOnlyStepRequiresAnEnum() => Reject(new ProbeCatalog(flows: [new("bad", "flows.probe.bad", [new("missing", CanonicalOnlyStateType: typeof(string))])]), "*enum*");
    [Fact] public void Build_CanonicalOnlyStepWithClosedEnum_IsAccepted() => Build(new ProbeCatalog(flows: [new("legacy", "flows.probe.legacy", [new("legacy", CanonicalOnlyStateType: typeof(LegacyStatus))])])).Modules.Should().ContainSingle();
    [Fact] public void Build_CanonicalOnlyStepCannotShadowRegisteredDefinition() => Reject(new ProbeCatalog(flows: [new("bad", "flows.probe.bad", [new("order", CanonicalOnlyStateType: typeof(LegacyStatus))])]), "*canonical-only*");
    [Fact] public void Build_EntryOnUnknownSlot_Throws() => Reject(Entry("probe.order.Lost->Unknown", CatalogEntryClassification.Fixed, FlowEntryType.Behaviour, new(typeof(ProbeDefinition))), "*Lost*Unknown*");
    [Fact] public void Build_FixedEntryWithSettingKey_Throws() => Reject(Entry("setting", CatalogEntryClassification.Fixed, FlowEntryType.Setting, new(typeof(ProbeDefinition)), "key"), "*Fixed*");
    [Fact] public void Build_FixedDecisionKind_Throws() => Reject(Entry("probe.routing", CatalogEntryClassification.Fixed, FlowEntryType.DecisionKind, new(typeof(ProbeDefinition))), "*Fixed*");
    [Fact] public void Build_FixedBehaviourWithoutImplementingType_Throws() => Reject(Entry("behavior", CatalogEntryClassification.Fixed, FlowEntryType.Behaviour), "*Fixed*");
    [Fact] public void Build_DefaultOverridableWithoutDefault_Throws() => Reject(Entry("setting", CatalogEntryClassification.DefaultOverridable), "*DefaultRef*");
    [Fact] public void Build_DefaultOverridableWithMissingConstant_Throws() => Reject(Entry("setting", CatalogEntryClassification.DefaultOverridable, defaultRef: new(typeof(Defaults), "Missing")), "*Missing*");
    [Fact] public void Build_OptionalOffNonBoolean_Throws() => Reject(Entry("setting", CatalogEntryClassification.OptionalOff, defaultRef: new(typeof(Defaults), nameof(Defaults.Text))), "*boolean*");
    [Fact] public void Build_OptionalOffTrueDefault_Throws() => Reject(Entry("setting", CatalogEntryClassification.OptionalOff, defaultRef: new(typeof(Defaults), nameof(Defaults.Enabled))), "*false*");
    [Fact] public void Build_OptionalOffWithoutConstant_Throws() => Reject(Entry("setting", CatalogEntryClassification.OptionalOff, settingKey: "arbitrary"), "*boolean*");
    [Fact] public void Build_TenantMustDefineWithoutReadinessCheck_Throws() => Reject(Entry("setup", CatalogEntryClassification.TenantMustDefine, FlowEntryType.Setup), "*ReadinessCheck*");
    [Fact] public void Build_AppliesWhenUnknownEntry_Throws() => Reject(Entry("setup", CatalogEntryClassification.TenantMustDefine, FlowEntryType.Setup, appliesWhen: new("missing"), readiness: "AccountsMapped"), "*missing*");
    [Fact] public void Build_AppliesWhenInvalidBoolean_Throws() => Reject(new ProbeCatalog(entries: [Off(), Setup("not-a-boolean")]), "*not-a-boolean*");
    [Fact] public void Build_AppliesWhenFalseDefaultBoolean_IsAccepted() => Build(new ProbeCatalog(entries: [Off(), Setup("true")])).Modules.Should().ContainSingle();
    [Fact] public void Build_AppliesWhenSlot_IsAccepted() => Build(new ProbeCatalog(entries: [new("threshold", FlowEntryType.Setup, CatalogEntryClassification.TenantMustDefine, "flows.probe.threshold", AppliesWhen: new("probe.order.Draft->Confirmed"), ReadinessCheck: "AccountsMapped")])).Modules.Should().ContainSingle();
    [Fact] public void Build_DefaultOverlayOnNonInsertionEdge_Throws() => Reject(Entry("probe.order.Confirmed->Done", CatalogEntryClassification.DefaultOverridable, FlowEntryType.Behaviour, new(typeof(ProbeDefinition))), "*insertion*");
    [Fact] public void Build_DefaultOverlayOnInsertion_IsDerivedFromItsAnchor()
    {
        var text = FlowCatalogYamlWriter.Write(Build(Entry("probe.order.Draft->Confirmed", CatalogEntryClassification.DefaultOverridable, FlowEntryType.Behaviour, new(typeof(ProbeDefinition)))));
        var catalog = Build(Entry("probe.order.Draft->Confirmed", CatalogEntryClassification.DefaultOverridable, FlowEntryType.Behaviour, new(typeof(ProbeDefinition))));
        var slot = catalog.Modules[0].Workflows[0].Slots.Single(slot => slot.From == "Draft" && slot.To == "Confirmed");
        slot.Classification.Should().Be(CatalogEntryClassification.DefaultOverridable);
        slot.ClassificationSource.Should().Be("declared");
        slot.Default.Should().EndWith("ProbeDefinition");
        text.Should().Contain("classification: \"DefaultOverridable\"");
    }
    [Theory]
    [InlineData("Enabled", true)]
    [InlineData("Unknown", false)]
    public void Build_AppliesWhenEnumValue_MustBelongToDeclaredDomain(string value, bool valid)
    {
        var catalog = new ProbeCatalog(entries: [new("mode", FlowEntryType.Setting, CatalogEntryClassification.DefaultOverridable, "flows.probe.mode", DefaultRef: new(typeof(Defaults), nameof(Defaults.Mode))), new("setup", FlowEntryType.Setup, CatalogEntryClassification.TenantMustDefine, "flows.probe.setup", AppliesWhen: new("mode", value), ReadinessCheck: "AccountsMapped")]);
        if (valid) { Build(catalog).Modules.Should().ContainSingle(); }
        else { Reject(catalog, "*Unknown*"); }
    }
    [Fact] public void Build_DuplicateEntryId_Throws() => Reject(new ProbeCatalog(entries: [Off(), Off()]), "*duplicate*off*");
    [Fact] public void Build_DuplicateKind_Throws() => FluentActions.Invoking(() => FlowCatalogBuilder.Build([], [new ProbeKind(), new ProbeKind()], [])).Should().Throw<InvalidOperationException>().WithMessage("*duplicate*probe.routing*");
    [Fact]
    public void Build_ConditionalDefaultOverlay_IsRejected() => Reject(Entry("probe.order.Draft->Confirmed",
        CatalogEntryClassification.DefaultOverridable, FlowEntryType.Behaviour, new(typeof(ProbeDefinition)), appliesWhen: new("probe.order.Confirmed->Done", "true")), "*unconditional*");

    [Fact]
    public void Build_ConstantIsNotAPlatformDefaultOverlay() => Reject(Entry("probe.order.Draft->Confirmed",
        CatalogEntryClassification.DefaultOverridable, FlowEntryType.Behaviour, new(typeof(Defaults), nameof(Defaults.Disabled))), "*overlay type*");

    [Fact]
    public void Build_ModuleCannotDeclareAnotherModulesSlot()
    {
        var foreign = new ProbeCatalog("other", entries: [new("probe.order.Draft->Confirmed", FlowEntryType.Behaviour,
            CatalogEntryClassification.DefaultOverridable, "flows.other.default", DefaultRef: new(typeof(ProbeDefinition)))]);
        FluentActions.Invoking(() => FlowCatalogBuilder.Build([new ProbeDefinition()], [new ProbeKind()], [new ProbeCatalog(), foreign]))
            .Should().Throw<InvalidOperationException>().WithMessage("*probe.order.Draft->Confirmed*other*");
    }
    [Fact] public void Build_UnclaimedKind_HasNoClassificationInTheModel() => Build(new ProbeCatalog()).Modules[0].DecisionKinds[0].Classification.Should().BeNull("an unclaimed kind is null in the model; only the YAML presentation writes unclassified");
    [Fact] public void Build_UnclaimedKind_IsWrittenUnclassified() => FlowCatalogYamlWriter.Write(Build(new ProbeCatalog())).Should().Contain("classification: \"unclassified\"").And.NotContain("classification_source: \"unclassified\"");
    [Fact] public void Writer_HasNoTimestampAndUsesLf()
    {
        var text = FlowCatalogYamlWriter.Write(Build(new ProbeCatalog()));
        text.Should().StartWith("# Generated from module declarations. Regenerate: pwsh scripts/flow-catalog-refresh.ps1\n");
        text.Should().NotContain("\r").And.NotContain("generated_at");
        text.Should().Contain("schema_version: 1").And.Contain("evaluation_mode: \"OnDemand\"").And.Contain("nullable: true").And.Contain("allowed_routing_kinds:");
    }
    [Fact] public void Build_DuplicateDefinition_Throws() => FluentActions.Invoking(() => FlowCatalogBuilder.Build([new ProbeDefinition(), new ProbeDefinition()], [new ProbeKind()], [])).Should().Throw<InvalidOperationException>().WithMessage("*duplicate*definition*");
    [Fact] public void Build_DuplicateModule_Throws() => FluentActions.Invoking(() => FlowCatalogBuilder.Build([], [], [new ProbeCatalog(), new ProbeCatalog()])).Should().Throw<InvalidOperationException>().WithMessage("*duplicate*module*");
    [Fact] public void Build_DuplicateFlow_Throws() => Reject(new ProbeCatalog(flows: [new("same", "flows.probe.same", []), new("same", "flows.probe.same", [])]), "*duplicate*flow*");
    [Fact] public void Build_FlowSlotOutsideGraph_Throws() => Reject(new ProbeCatalog(flows: [new("bad", "flows.probe.bad", [new("order", new("Lost", "Unknown"))])]), "*unknown slot*");
    [Fact] public void Build_InvalidEntryEnum_Throws() => Reject(Entry("bad", (CatalogEntryClassification)0), "*Invalid class/type*");
    [Fact] public void Build_InvalidEntryType_Throws() => Reject(Entry("bad", CatalogEntryClassification.OptionalOff, (FlowEntryType)0), "*Invalid class/type*");
    [Fact] public void Build_FixedBehaviourWithConcreteType_IsRecorded() => Build(Entry("behavior", CatalogEntryClassification.Fixed, FlowEntryType.Behaviour, new(typeof(ProbeDefinition)))).Modules[0].Entries.Should().ContainSingle().Which.Classification.Should().Be(CatalogEntryClassification.Fixed);
    [Fact] public void Build_DefaultDecisionType_IsRecorded()
    {
        var kind = Build(Entry("probe.routing", CatalogEntryClassification.DefaultOverridable, FlowEntryType.DecisionKind, new(typeof(ProbeDefinition)))).Modules[0].DecisionKinds[0];
        kind.Classification.Should().Be(CatalogEntryClassification.DefaultOverridable);
        kind.Default.Should().EndWith("ProbeDefinition");
        kind.ClassificationSource.Should().Be("declared");
    }
    [Fact] public void Build_StaticPlatformDefault_IsAccepted() => Build(Entry("probe.routing", CatalogEntryClassification.DefaultOverridable, FlowEntryType.DecisionKind, new(typeof(StaticRules)))).Modules[0].DecisionKinds[0].Default.Should().EndWith("StaticRules");
    [Fact] public void Build_StaticFixedBehaviour_IsAccepted() => Build(Entry("behavior", CatalogEntryClassification.Fixed, FlowEntryType.Behaviour, new(typeof(StaticRules)))).Modules[0].Entries[0].Classification.Should().Be(CatalogEntryClassification.Fixed);
    [Fact] public void Build_DefaultConstant_IsRecorded() => Build(Entry("text", CatalogEntryClassification.DefaultOverridable, defaultRef: new(typeof(Defaults), nameof(Defaults.Text)))).Modules[0].Entries[0].Default.Should().EndWith("Defaults.Text");
    [Fact] public void Build_ConditionalValueWithoutClosedDomain_Throws() => Reject(new ProbeCatalog(entries: [new("text", FlowEntryType.Setting, CatalogEntryClassification.DefaultOverridable, "flows.probe.text", DefaultRef: new(typeof(Defaults), nameof(Defaults.Text))), new("setup", FlowEntryType.Setup, CatalogEntryClassification.TenantMustDefine, "flows.probe.setup", AppliesWhen: new("text", "arbitrary"), ReadinessCheck: "AccountsMapped")]), "*no declared closed domain*");
    [Fact] public void Writer_PermissionRoleChanges_AreNotLostAsAnUnorderedSet()
    {
        var original = FlowCatalogYamlWriter.Write(FlowCatalogBuilder.Build([new ProbeDefinition()], [new ProbeKind()], []));
        var changed = FlowCatalogYamlWriter.Write(FlowCatalogBuilder.Build([new ProbeDefinition()], [new ProbeKind(swapPermissions: true)], []));
        original.Should().NotBe(changed, "swapping read and author permissions must produce catalogue drift even when the permission set is unchanged");
    }
    [Fact] public void Build_SnapshotsInputs_AndDoesNotExposeMutableLists()
    {
        var entries = new List<FlowEntryDescriptor> { Off() };
        var built = Build(new ProbeCatalog(entries: entries));
        var before = FlowCatalogYamlWriter.Write(built);
        entries.Clear();
        FlowCatalogYamlWriter.Write(built).Should().Be(before);
        built.Modules.Should().NotBeAssignableTo<List<FlowCatalogModule>>();
    }
    private static FlowCatalog Build(IModuleFlowCatalog catalog) => FlowCatalogBuilder.Build([new ProbeDefinition()], [new ProbeKind()], [catalog]);
    private static void Reject(IModuleFlowCatalog catalog, string message) => FluentActions.Invoking(() => Build(catalog)).Should().Throw<InvalidOperationException>().WithMessage(message);
    private static ProbeCatalog Entry(string id, CatalogEntryClassification classification, FlowEntryType type = FlowEntryType.Setting, FlowDefaultReference? defaultRef = null, string? settingKey = null, FlowCondition? appliesWhen = null, string? readiness = null) => new(entries: [new(id, type, classification, "flows.probe.entry", settingKey, defaultRef, appliesWhen, readiness)]);
    private static FlowEntryDescriptor Off() => new("off", FlowEntryType.Setting, CatalogEntryClassification.OptionalOff, "flows.probe.off", "enabled", new(typeof(Defaults), nameof(Defaults.Disabled)));
    private static FlowEntryDescriptor Setup(string value) => new("setup", FlowEntryType.Setup, CatalogEntryClassification.TenantMustDefine, "flows.probe.setup", AppliesWhen: new("off", value), ReadinessCheck: "AccountsMapped");
    private enum LegacyStatus { Draft = 1, Done = 2 }
    public static class StaticRules { public static bool Allows() => true; }
    public enum SwitchMode { Disabled = 0, Enabled = 1 }
    public static class Defaults { public const SwitchMode Mode = SwitchMode.Disabled; public const bool Disabled = false; public const bool Enabled = true; public const string Text = "text"; }
}

internal sealed class ProbeCatalog(string module = "probe", IReadOnlyList<FlowDescriptor>? flows = null, IReadOnlyList<FlowEntryDescriptor>? entries = null) : IModuleFlowCatalog
{
    public string ModuleName => module;
    public string DescriptionKeyPrefix => "flows." + module;
    public IReadOnlyList<FlowDescriptor> Flows => flows ?? [];
    public IReadOnlyList<FlowEntryDescriptor> Entries => entries ?? [];
}
internal sealed class ProbeKind(string key = "probe.routing", IReadOnlyList<string>? values = null, bool swapPermissions = false) : IDecisionKindDeclaration
{
    public string OwningModuleId => Descriptor.Key.Module;
    public DecisionKindDescriptor Descriptor { get; } = new() { Key = DecisionKindKey.From(key), SchemaVersion = 1, EvaluationMode = EvaluationMode.OnDemand, Facts = [new("mode", FactType.Enum, true, values ?? ["B", "A"])], OutcomeFields = [new("action", FactType.Code)], ReadPermission = swapPermissions ? "author" : "read", AuthorPermission = swapPermissions ? "read" : "author", ApprovePermission = "approve", ReadTracePermission = "trace", ContainsPersonalData = false };
    public IDecisionOutcomeValidator? OutcomeValidator => null;
    public string? TraceSchema => null;
}
