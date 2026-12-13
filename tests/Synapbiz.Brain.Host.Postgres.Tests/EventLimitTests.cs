using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Synapbiz.Brain.Process;
using Synapbiz.Brain.Process.Hosting;

namespace Synapbiz.Brain.Host.Postgres.Tests;

/// <summary>Scan #18: the fan-out of one event, the pending inbox rows of one instance and the events an instance buffers are bounded.</summary>
public sealed class EventLimitTests
{
    private const string Inbox = "host.inbox.full";

    private static ProcessEvent Broadcast(string eventId, string? instanceId = null, string name = "broadcast") =>
        new("t-1", eventId, name, null, "{}", instanceId);

    private static ProcessEvent Early(string eventId, string id, string payload = "{\"text\":\"first\"}") =>
        new("t-1", eventId, "early", null, payload, id);

    private static BrainProcess WaitBuffered() =>
        Fixtures.HostEdited("wait-accepts", text => text.Replace("host.waitaccepts", "host.waitbuffered", StringComparison.Ordinal).Replace("\"accepts\": [\"reply\"]", "\"accepts\": [\"early\"]", StringComparison.Ordinal));

    private static BrainProcess WaitOpened() =>
        Fixtures.HostEdited("wait-any", text => text.Replace("host.waitany", "host.waitopened", StringComparison.Ordinal).Replace("broadcast", "case.opened", StringComparison.Ordinal));

    // A. The fan-out of one event.

    [Fact]
    public async Task AnEventThatReachesMoreInstancesThanTheFanOutLimitIsRefusedAndNothingIsWritten()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxEventFanOut = 2);
        rig.Catalog.Add(WaitOpened(), Fixtures.Host("trigger-event"));
        await rig.Engine.ActivateAsync(new ProcessActivation(rig.Tenant, "host.trigger_event", null, "{\"site\":\"s-1\"}"));
        foreach (var key in new[] { "k-1", "k-2", "k-3" })
        {
            await rig.StartAsync("host.waitopened", key);
        }

        var act = () => rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-1", "case.opened", null, "{\"case_ref\":\"c-9\",\"visit_date\":\"2027-02-01\"}"));

        var thrown = (await act.Should().ThrowAsync<ArgumentException>()).Which;
        thrown.ParamName.Should().Be("processEvent");
        thrown.Message.Should().StartWith("The event reaches more than 2 waiting instances; narrow it with a correlation or raise ProcessHostOptions.MaxEventFanOut.");
        (await rig.CountAsync("process_inbox")).Should().Be(0);
        (await rig.CountAsync("process_event")).Should().Be(0);
        (await rig.CountAsync("process_instance", "process_id = 'host.trigger_event'")).Should().Be(0, "the start the trigger would have queued is rolled back with everything else");
        (await rig.CountAsync("process_instance")).Should().Be(3);

        rig.Provider.GetRequiredService<IOptions<ProcessHostOptions>>().Value.MaxEventFanOut = 3;
        var again = await rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-1", "case.opened", null, "{\"case_ref\":\"c-9\",\"visit_date\":\"2027-02-01\"}"));

        again.Should().Be(new PublishResult(PublishStatus.Queued, 4), "the same event id is not a duplicate: the refused publish left no event id row");
        (await rig.CountAsync("process_inbox", "kind = 2")).Should().Be(3);
    }

    [Fact]
    public async Task AnEventThatReachesExactlyTheFanOutLimitIsQueuedForEveryInstance()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxEventFanOut = 2);
        rig.Catalog.Add(Fixtures.Host("wait-any"));
        await rig.StartAsync("host.waitany", "k-1");
        await rig.StartAsync("host.waitany", "k-2");

        var result = await rig.Engine.PublishEventAsync(Broadcast("e-1"));
        await rig.DrainAsync();

        result.Should().Be(new PublishResult(PublishStatus.Queued, 2));
        (await rig.CountAsync("process_inbox", "status = 2")).Should().Be(2);
        (await rig.CountAsync("process_instance", "result = 'heard'")).Should().Be(2);
    }

    [Fact]
    public async Task AnEventForOneInstanceIsNotLimitedByTheFanOut()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxEventFanOut = 1);
        rig.Catalog.Add(Fixtures.Host("wait-any"));
        var a = await rig.StartAsync("host.waitany", "k-1");
        await rig.StartAsync("host.waitany", "k-2");

        var result = await rig.Engine.PublishEventAsync(Broadcast("e-1", a));

        result.Should().Be(new PublishResult(PublishStatus.Queued, 1));
    }

    [Fact]
    public async Task TheStoreReturnsAtMostTheLimitOfWaitingInstancesInIdOrder()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Catalog.Add(Fixtures.Host("wait-any"));
        var ids = new List<string>();
        foreach (var key in new[] { "k-1", "k-2", "k-3", "k-4" })
        {
            ids.Add(await rig.StartAsync("host.waitany", key));
        }

        await using var session = await rig.Store.BeginAsync(CancellationToken.None);
        var two = await session.FindWaitingInstancesAsync(rig.Tenant, "broadcast", null, 2, CancellationToken.None);
        var all = await session.FindWaitingInstancesAsync(rig.Tenant, "broadcast", null, 10, CancellationToken.None);

        two.Select(candidate => candidate.InstanceId).Should().Equal(all.Select(candidate => candidate.InstanceId).Take(2));
        all.Should().HaveCount(4);
        all.Select(candidate => candidate.InstanceId).Should().BeInAscendingOrder(StringComparer.Ordinal).And.BeEquivalentTo(ids);
    }

    // B. The pending inbox rows of one instance.

    [Fact]
    public async Task AnInstanceThatHoldsTheLimitOfPendingInboxRowsIsSkippedAndTheEventHasNoTarget()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxPendingInboxPerInstance = 2);
        rig.Catalog.Add(Fixtures.Host("wait-any"));
        await rig.StartAsync("host.waitany", "k-1");

        var first = await rig.Engine.PublishEventAsync(Broadcast("e-1"));
        var second = await rig.Engine.PublishEventAsync(Broadcast("e-2"));
        var third = await rig.Engine.PublishEventAsync(Broadcast("e-3"));

        first.Should().Be(new PublishResult(PublishStatus.Queued, 1));
        second.Should().Be(new PublishResult(PublishStatus.Queued, 1));
        third.Should().Be(new PublishResult(PublishStatus.NoTarget, 0));
        (await rig.CountAsync("process_inbox")).Should().Be(2);
        (await rig.CountAsync("process_event")).Should().Be(3, "the event id is kept, so a retry of the same id is a duplicate");
        rig.Logs.Entries.Should().ContainSingle(entry => entry.Message.StartsWith("process.event.dropped_inbox_full", StringComparison.Ordinal))
            .Which.Message.Should().Contain("t-1").And.Contain("broadcast").And.NotContain("{}");
    }

    [Fact]
    public async Task OnlyTheInstancesThatAreFullAreSkippedAndAFullInstanceIsServedAgainOnceThePumpHasDrainedIt()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxPendingInboxPerInstance = 1);
        rig.Catalog.Add(Fixtures.Host("wait-any"));
        var c = await rig.StartAsync("host.waitany", "k-3");
        var d = await rig.StartAsync("host.waitany", "k-4");
        await rig.Engine.PublishEventAsync(Broadcast("e-1", c));

        var result = await rig.Engine.PublishEventAsync(Broadcast("e-2"));

        result.Should().Be(new PublishResult(PublishStatus.Queued, 1), "c holds a pending row already; only d is reached");
        (await rig.CountAsync("process_inbox", "instance_id = @i and status = 1", ("i", d))).Should().Be(1);
        (await rig.CountAsync("process_inbox", "instance_id = @i and status = 1", ("i", c))).Should().Be(1);
        await rig.DrainAsync();
        (await rig.Engine.GetInstanceAsync(rig.Tenant, c))!.Result.Should().Be("heard");
    }

    [Fact]
    public async Task OnlyPendingRowsCountAgainstThePendingInboxLimitNotTheOnesThePumpHasClosed()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxPendingInboxPerInstance = 1);
        rig.Catalog.Add(WaitBuffered());
        var id = await rig.StartAsync("host.waitbuffered", "k-1", "{\"case_ref\":\"c-1\"}");
        await rig.Engine.PublishEventAsync(Early("e-1", id));
        await rig.DrainAsync();
        (await rig.CountAsync("process_inbox", "status = 2")).Should().Be(1);

        var next = await rig.Engine.PublishEventAsync(Early("e-2", id));

        next.Should().Be(new PublishResult(PublishStatus.Queued, 1));
    }

    [Fact]
    public async Task AnEventForOneInstanceIsHeldToThePendingInboxLimitToo()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxPendingInboxPerInstance = 2);
        rig.Catalog.Add(WaitBuffered());
        var id = await rig.StartAsync("host.waitbuffered", "k-1", "{\"case_ref\":\"c-1\"}");

        var first = await rig.Engine.PublishEventAsync(Early("e-1", id));
        var second = await rig.Engine.PublishEventAsync(Early("e-2", id));
        var third = await rig.Engine.PublishEventAsync(Early("e-3", id));

        first.Status.Should().Be(PublishStatus.Queued);
        second.Status.Should().Be(PublishStatus.Queued);
        third.Should().Be(new PublishResult(PublishStatus.NoTarget, 0));
        (await rig.CountAsync("process_inbox")).Should().Be(2);
    }

    // C. The events an instance buffers in its state.

    [Fact]
    public async Task TheEventThatWouldTakeTheBufferOverTheCountLimitIsRejectedWithTheCodeAndTheStateKeepsTheOthers()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventsPerInstance = 1);
        rig.Catalog.Add(Fixtures.Host("buffer"));
        var id = await rig.StartAsync("host.buffer", "k-1");

        await rig.Engine.PublishEventAsync(Early("e-1", id));
        await rig.Engine.PublishEventAsync(Early("e-2", id, "{\"text\":\"second\"}"));
        await rig.DrainAsync();

        var info = await rig.Engine.GetInstanceAsync(rig.Tenant, id);
        info!.State!.Inbox.Select(item => item.PayloadJson).Should().Equal("{\"text\":\"first\"}");
        (await rig.ColumnAsync<string?>("select code from {schema}.process_inbox order by inbox_id")).Should().Equal(null, Inbox);
        (await rig.ColumnAsync<short>("select status from {schema}.process_inbox order by inbox_id")).Should().Equal((short)2, (short)3);
        rig.Logs.Entries.Should().Contain(entry => entry.Message.StartsWith("process.inbox.refused", StringComparison.Ordinal) && entry.Message.Contains(Inbox, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheBufferByteLimitCountsTheUtf8BytesOfNameCorrelationAndPayload()
    {
        // "early" (5) + {"text":"first"} (16) = 21 bytes; a second one makes 42.
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventBytesPerInstance = 30);
        rig.Catalog.Add(Fixtures.Host("buffer"));
        var id = await rig.StartAsync("host.buffer", "k-1");

        await rig.Engine.PublishEventAsync(Early("e-1", id));
        await rig.Engine.PublishEventAsync(Early("e-2", id));
        await rig.DrainAsync();

        (await rig.Engine.GetInstanceAsync(rig.Tenant, id))!.State!.Inbox.Should().HaveCount(1);
        (await rig.CountAsync("process_inbox", "status = 3 and code = @c", ("c", Inbox))).Should().Be(1);
    }

    [Fact]
    public async Task TheBufferByteLimitCountsBytesNotCharactersAndAnEventExactlyAtTheLimitIsBuffered()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventBytesPerInstance = 20);
        rig.Catalog.Add(Fixtures.Host("buffer"));
        var id = await rig.StartAsync("host.buffer", "k-1");
        var exact = "{\"text\":\"" + new string('x', 4) + "\"}"; // 5 + 15 = 20 bytes
        var wide = "{\"text\":\"" + new string('é', 3) + "\"}"; // 5 + 17 = 22 bytes, 19 characters

        await rig.Engine.PublishEventAsync(Early("e-1", id, wide));
        await rig.DrainAsync();
        (await rig.Engine.GetInstanceAsync(rig.Tenant, id))!.State!.Inbox.Should().BeEmpty();
        await rig.Engine.PublishEventAsync(Early("e-2", id, exact));
        await rig.DrainAsync();

        (await rig.Engine.GetInstanceAsync(rig.Tenant, id))!.State!.Inbox.Should().HaveCount(1);
        (await rig.ColumnAsync<string?>("select code from {schema}.process_inbox order by inbox_id")).Should().Equal(Inbox, null);
    }

    [Fact]
    public async Task TheCorrelationOfABufferedEventCountsAgainstTheByteLimit()
    {
        // "early" (5) + "{}" (2) = 7 bytes alone; with a ten-byte correlation 17.
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventBytesPerInstance = 10);
        rig.Catalog.Add(Fixtures.Host("buffer"));
        var id = await rig.StartAsync("host.buffer", "k-1");

        await rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-1", "early", "0123456789", "{}", id));
        await rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-2", "early", null, "{}", id));
        await rig.DrainAsync();

        (await rig.ColumnAsync<string?>("select code from {schema}.process_inbox order by inbox_id")).Should().Equal(Inbox, null);
        (await rig.Engine.GetInstanceAsync(rig.Tenant, id))!.State!.Inbox.Should().ContainSingle().Which.Correlation.Should().BeNull();
    }

    [Fact]
    public async Task ConsumingABufferedEventIsNeverRefusedAndFreesRoomForTheNext()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventsPerInstance = 1);
        rig.Catalog.Add(Fixtures.Host("buffer"));
        var id = await rig.StartAsync("host.buffer", "k-1");
        await rig.Engine.PublishEventAsync(Early("e-1", id));
        await rig.DrainAsync();

        var task = (await rig.Engine.ListOpenTasksAsync(rig.Tenant, "work_q")).Single();
        var completed = await rig.Engine.CompleteTaskAsync(rig.Tenant, task.TaskId, "go", "{}");

        completed.Disposition.Should().Be(AdvanceDisposition.Applied);
        var done = await rig.Engine.GetInstanceAsync(rig.Tenant, id);
        done!.Result.Should().Be("consumed");
        done.State!.Inbox.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEventThatAWaitConsumesIsAppliedEvenWhenTheBufferIsOverTheLimit()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventsPerInstance = 1);
        rig.Catalog.Add(WaitBuffered());
        var id = await rig.StartAsync("host.waitbuffered", "k-1", "{\"case_ref\":\"c-1\"}");
        await rig.Engine.PublishEventAsync(Early("e-1", id));
        await rig.DrainAsync();
        (await rig.Engine.GetInstanceAsync(rig.Tenant, id))!.State!.Inbox.Should().HaveCount(1);
        rig.Provider.GetRequiredService<IOptions<ProcessHostOptions>>().Value.MaxBufferedEventBytesPerInstance = 1; // the buffer is over the limit now

        var result = await rig.Engine.PublishEventAsync(new ProcessEvent(rig.Tenant, "e-2", "reply", "c-1", "{\"text\":\"a-1\"}"));
        await rig.DrainAsync();

        result.Should().Be(new PublishResult(PublishStatus.Queued, 1));
        var info = await rig.Engine.GetInstanceAsync(rig.Tenant, id);
        info!.Result.Should().Be("replied");
        (await rig.CountAsync("process_inbox", "status = 3")).Should().Be(0);
    }

    [Fact]
    public async Task ARefusedEventLeavesTheInstanceRevisionAndHistoryUntouched()
    {
        await using var rig = await Rig.CreateAsync(configureHost: host => host.MaxBufferedEventsPerInstance = 1);
        rig.Catalog.Add(Fixtures.Host("buffer"));
        var id = await rig.StartAsync("host.buffer", "k-1");
        await rig.Engine.PublishEventAsync(Early("e-1", id));
        await rig.DrainAsync();
        var revision = await rig.ScalarAsync<long>("select revision from {schema}.process_instance where instance_id = @i", ("i", id));
        var history = await rig.CountAsync("process_history");

        await rig.Engine.PublishEventAsync(Early("e-2", id, "{\"text\":\"second\"}"));
        await rig.DrainAsync();

        (await rig.ScalarAsync<long>("select revision from {schema}.process_instance where instance_id = @i", ("i", id))).Should().Be(revision);
        (await rig.CountAsync("process_history")).Should().Be(history);
    }
}
