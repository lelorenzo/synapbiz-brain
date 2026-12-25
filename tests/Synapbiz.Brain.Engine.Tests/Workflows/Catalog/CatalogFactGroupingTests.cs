using FluentAssertions;
using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Decisions.Contracts.Validation;
using Nuvora.Workflows.Engine.Catalog;

namespace Nuvora.UnitTests.Workflows.Catalog;

public sealed class CatalogFactGroupingTests
{
    private sealed class Kind(string key, string localName, FactType type = FactType.Decimal) : IDecisionKindDeclaration
    {
        public string OwningModuleId => Descriptor.Key.Module;
        public DecisionKindDescriptor Descriptor { get; } = new ProbeKind(key).Descriptor with
        {
            Facts = [new(localName, type, CatalogFactId: "sales.order.total")],
        };
        public IDecisionOutcomeValidator? OutcomeValidator => null;
        public string? TraceSchema => null;
    }

    [Fact]
    public void Facts_AreGroupedByCatalogFactId()
    {
        var catalog = FlowCatalogBuilder.Build([], [new Kind("sales.routing", "Amount"), new Kind("procurement.routing", "amount")], []);
        catalog.Modules.Single(m => m.Module == "sales").Facts.Should().ContainSingle().Which
            .Should().Be(new CatalogSharedFact("sales.order.total", "Decimal"));
        catalog.Modules.SelectMany(m => m.Facts).Should().ContainSingle();
        catalog.Modules.SelectMany(m => m.DecisionKinds).SelectMany(k => k.Facts).Select(f => f.Name).Should().BeEquivalentTo("Amount", "amount");
        catalog.Modules.SelectMany(m => m.DecisionKinds).SelectMany(k => k.Facts).Should().OnlyContain(f => f.CatalogFactId == "sales.order.total");
    }

    [Fact]
    public void Builder_RefusesInconsistentSharedFactTypes_AndEmitsFingerprints()
    {
        var build = () => FlowCatalogBuilder.Build([], [new Kind("sales.a", "x"), new Kind("sales.b", "x", FactType.Code)], []);
        build.Should().Throw<InvalidOperationException>();
        var kind = new Kind("sales.routing", "Amount");
        FlowCatalogBuilder.Build([], [kind], []).Modules.Single().DecisionKinds.Single().SchemaFingerprint
            .Should().Be(DecisionKindSchemaFingerprint.Compute(kind.Descriptor));
    }
}
