using FluentAssertions;
using Synapbiz.Brain.Process;
using Synapbiz.Brain.Process.Hosting;

namespace Synapbiz.Brain.Host.Postgres.Tests;

/// <summary>
/// Scan finding 31: an identifier, an event name or a correlation that holds a control character, a line or paragraph separator or an
/// unpaired surrogate could forge a rendered log line, so the guards refuse them.
/// </summary>
public sealed class ControlCharacterTests
{
    public static TheoryData<string> Refused
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var code in new[] { 0x0D, 0x0A, 0x09, 0x00, 0x1B, 0x7F, 0x85, 0x9B, 0x2028, 0x2029 })
            {
                data.Add("a" + (char)code + "b");
            }

            data.Add("a" + (char)0xD800 + "b");
            data.Add("a" + (char)0xD800);
            data.Add("a" + (char)0xDC00 + "b");
            data.Add(((char)0xDC00).ToString());
            data.Add("" + (char)0xDC00 + (char)0xD800);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void AnIdWithAControlCharacterOrAnUnpairedSurrogateIsRefused(string value)
    {
        var act = () => Guard.Id(value, "id");

        act.Should().Throw<ArgumentException>()
            .WithMessage("The value must not contain control characters or unpaired surrogates.*")
            .Which.ParamName.Should().Be("id");
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void NoControlRefusesTheSameTextsAndAllowsNull(string value)
    {
        var act = () => Guard.NoControl(value, "name");

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("name");
        Guard.NoControl(null, "name");
    }

    [Fact]
    public void AValidSurrogatePairAndOrdinaryTextAreAccepted()
    {
        Guard.Id("case-😀-é", "id");
        Guard.NoControl("reply 😀", "name");
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task TheEventIdTheNameAndTheCorrelationAreRefusedBeforeAnythingIsWritten(string value)
    {
        await using var rig = await Rig.CreateAsync();
        rig.Catalog.Add(Fixtures.Host("wait-reply"));
        await rig.StartAsync("host.wait", "k-1");

        var badId = () => rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, value, "reply", "c-1", "{}"));
        var badName = () => rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-1", value, "c-1", "{}"));
        var badCorrelation = () => rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-1", "reply", value, "{}"));

        (await badId.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("EventId");
        (await badName.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("Name");
        (await badCorrelation.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("Correlation");
        (await rig.CountAsync("process_event")).Should().Be(0);
    }

    [Fact]
    public async Task AnEventWithAValidSurrogatePairInItsKeysIsAccepted()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Catalog.Add(Fixtures.Host("wait-reply"));
        await rig.StartAsync("host.wait", "k-1");

        var result = await rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-😀", "reply😀", "c-😀", "{}"));

        result.Status.Should().NotBe(PublishStatus.Duplicate);
    }
}
