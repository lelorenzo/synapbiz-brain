using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Synapbiz.Brain.Process;
using Synapbiz.Brain.Process.Hosting;

namespace Synapbiz.Brain.Host.Postgres.Tests;

/// <summary>
/// Scan finding 18, second part: the inputs a caller hands to the engine (the input of a start, the input of an activation, the data a task
/// is completed with) are bounded in UTF-8 bytes before they are parsed, and the name and the correlation of an event in characters.
/// </summary>
public sealed class InputLimitTests
{
    private static string Object(int bytes) => "{\"case_ref\":\"" + new string('x', bytes - "{\"case_ref\":\"\"}".Length) + "\"}";

    [Fact]
    public async Task TheInputOfAStartOverTheByteLimitIsRefusedBeforeItIsParsedAndNothingIsWritten()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxInputBytes = 64);
        rig.Catalog.Add(Fixtures.Host("wait-reply"));

        var act = () => rig.Engine.StartAsync(new StartRequest(rig.Tenant, "host.wait", "k-1", Object(65)));

        (await act.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("InputJson");
        (await rig.CountAsync("process_instance")).Should().Be(0);
    }

    [Fact]
    public async Task TheInputOfAStartExactlyAtTheLimitIsAcceptedAndTheLimitCountsUtf8BytesNotCharacters()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxInputBytes = 64);
        rig.Catalog.Add(Fixtures.Host("wait-reply"));
        var wide = "{\"case_ref\":\"" + new string('é', 30) + "\"}";

        var accepted = await rig.Engine.StartAsync(new StartRequest(rig.Tenant, "host.wait", "k-1", Object(64)));
        var refused = () => rig.Engine.StartAsync(new StartRequest(rig.Tenant, "host.wait", "k-2", wide));

        accepted.Created.Should().BeTrue();
        wide.Length.Should().BeLessThan(64);
        (await refused.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("InputJson");
    }

    [Fact]
    public async Task TheInputOfAnActivationOverTheByteLimitIsRefusedAndNothingIsWritten()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxInputBytes = 64);
        rig.Catalog.Add(Fixtures.Host("trigger-schedule"));

        var act = () => rig.Engine.ActivateAsync(new ProcessActivation(rig.Tenant, "host.trigger_schedule", "Test/Fixed", "{\"site\":\"" + new string('x', 64) + "\"}"));

        (await act.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("InputJson");
        (await rig.CountAsync("process_activation")).Should().Be(0);
    }

    [Fact]
    public async Task TheDataOfACompletedTaskOverTheByteLimitIsRefusedBeforeItIsParsed()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxInputBytes = 64);

        var act = () => rig.Engine.CompleteTaskAsync(rig.Tenant, "task-1", "approve", "{\"note\":\"" + new string('x', 64) + "\"}");

        (await act.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("dataJson");
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Correlation")]
    public async Task TheNameAndTheCorrelationOfAnEventOverTheLengthLimitAreRefusedAndTheLimitItselfIsAccepted(string member)
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxEventKeyLength = 16);
        rig.Catalog.Add(Fixtures.Host("wait-reply"));
        await rig.StartAsync("host.wait", "k-1");
        ProcessEvent Event(string eventId, int length) => member == "Name"
            ? new ProcessEvent(rig.Tenant, eventId, new string('n', length), "c-1", "{}")
            : new ProcessEvent(rig.Tenant, eventId, "reply", new string('c', length), "{}");

        var accepted = await rig.Engine.PublishEventAsync(Event("e-1", 16));
        var refused = () => rig.Engine.PublishEventAsync(Event("e-2", 17));

        accepted.Status.Should().NotBe(PublishStatus.Duplicate);
        (await refused.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be(member);
        (await rig.CountAsync("process_event")).Should().Be(1);
    }

    [Fact]
    public void TheDefaultsAre1MiBForTheInputsAnd256CharactersForTheEventKeys()
    {
        var options = new ProcessHostOptions();

        options.MaxInputBytes.Should().Be(1_048_576);
        options.MaxEventKeyLength.Should().Be(256);
    }

    [Theory]
    [InlineData("MaxInputBytes", 0)]
    [InlineData("MaxInputBytes", 16 * 1024 * 1024 + 1)]
    [InlineData("MaxEventKeyLength", 0)]
    [InlineData("MaxEventKeyLength", 1025)]
    public void ALimitOutsideItsRangeFailsOnFirstResolutionAndNamesTheMember(string member, int value)
    {
        var services = new ServiceCollection();
        _ = services.AddBrainProcessHostPostgres(
            store => store.ConnectionString = "Host=localhost;Database=x",
            host =>
            {
                if (member == "MaxInputBytes")
                {
                    host.MaxInputBytes = value;
                }
                else
                {
                    host.MaxEventKeyLength = value;
                }
            });
        using var provider = services.BuildServiceProvider();

        var act = () => provider.GetRequiredService<IOptions<ProcessHostOptions>>().Value;

        act.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain(member);
    }
}
