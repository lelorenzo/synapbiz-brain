using FluentAssertions;
using Nuvora.Decisions.Contracts;

namespace Synapbiz.Brain.Spec.Tests;

/// <summary>
/// Scan finding 32: System.Text.Json defers two failures until a member is read (a duplicate member name, an unpaired surrogate escape).
/// The loader and the contract parser must still answer with their documented failure, never with a runtime exception.
/// </summary>
public sealed class MalformedIJsonTests
{
    private const string Lone = "\\ud800";

    public static TheoryData<string> Texts => new()
    {
        """{ "$spec": "brain.rule@1", "id": "a", "id": "b", "version": 1 }""",
        """{ "$spec": "brain.rule@1", "id": "a", "version": 1, "meta": { "x": { "y": { "z": 1, "z": 2 } } } }""",
        $$"""{ "$spec": "brain.rule@1", "id": "{{Lone}}", "version": 1 }""",
        $$"""{ "$spec": "brain.rule@1", "id": "a", "version": 1, "{{Lone}}": 1 }""",
    };

    public static TheoryData<string> ContractTexts => new()
    {
        """{ "module": "sales", "module": "other", "schemaVersion": 1, "facts": [], "kinds": [] }""",
        """{ "module": "sales", "schemaVersion": 1, "facts": [], "kinds": [], "x": { "a": { "b": { "c": 1, "c": 2 } } } }""",
        $$"""{ "module": "{{Lone}}", "schemaVersion": 1, "facts": [], "kinds": [] }""",
        $$"""{ "module": "sales", "schemaVersion": 1, "facts": [], "kinds": [], "{{Lone}}": 1 }""",
    };

    [Theory]
    [MemberData(nameof(Texts))]
    public void ARuleWithADuplicateMemberOrAnUnpairedSurrogateFailsAsInvalidJson(string json)
    {
        var result = BrainRuleLoader.Load(json, []);

        result.Rule.Should().BeNull();
        result.Errors.Should().ContainSingle().Which.Code.Should().Be("spec.json.invalid");
    }

    [Theory]
    [MemberData(nameof(ContractTexts))]
    public void AContractWithADuplicateMemberOrAnUnpairedSurrogateIsRefusedAsMalformed(string json)
    {
        var error = Assert.Throws<DecisionEngineException>(() => BrainContract.Parse(json));

        error.ErrorCode.Should().Be("brain.contract.malformed");
        error.Message.Should().Be("$: the contract is not valid JSON: duplicate member names or an unreadable string.");
        error.Args!["path"].Should().Be("$");
    }
}
