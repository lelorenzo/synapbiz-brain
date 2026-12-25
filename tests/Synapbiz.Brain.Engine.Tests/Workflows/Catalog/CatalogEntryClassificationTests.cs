using FluentAssertions;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.UnitTests.Workflows.Catalog;

public sealed class CatalogEntryClassificationTests
{
    [Fact]
    public void Ordinals_ArePinned()
    {
        var type = typeof(CanonicalSlot).Assembly.GetType("Nuvora.Workflows.Contracts.Catalog.CatalogEntryClassification");
        type.Should().NotBeNull("the flow catalogue must publish its closed classification vocabulary");
        Enum.GetNames(type!).Should().Equal("Fixed", "DefaultOverridable", "OptionalOff", "TenantMustDefine");
        Enum.GetValues(type!).Cast<object>().Select(Convert.ToInt32).Should().Equal(1, 2, 3, 4);
    }
}
