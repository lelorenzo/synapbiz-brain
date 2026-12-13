using Microsoft.Extensions.Options;

namespace Synapbiz.Brain.Process.Hosting;

/// <summary>The settings of the pump and the worker.</summary>
public sealed class ProcessHostOptions
{
    /// <summary>How long the worker waits after a pass that handled nothing.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How many items of each kind one pass handles, from 1 to 1000.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>How many port calls run at once in one pump, from 1 to 256.</summary>
    public int MaxConcurrentEffects { get; set; } = 8;

    /// <summary>How long a port call may take before the host gives up on it.</summary>
    public TimeSpan PortTimeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How long a claimed effect stays claimed; must be longer than <see cref="PortTimeout"/>.</summary>
    public TimeSpan EffectLease { get; set; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How late a schedule occurrence may be handled and still count as on time, from zero. An occurrence handled later than this
    /// has been missed (the host was down or late), and the misfire policy of its schedule decides what happens. At the boundary
    /// (exactly this late) the occurrence is on time.
    /// </summary>
    public TimeSpan ScheduleMisfireGrace { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The longest <see cref="IProcessEngine.PurgeInstanceAsync"/> keeps trying to lock a whole tree that another transaction holds,
    /// from just above zero to five minutes. A purge never waits for a row lock: it tries, gives the locks back and tries again after
    /// a short randomized pause. When this time has passed since the call began the result is <see cref="PurgeStatus.Refused"/> with
    /// the code <c>process.purge.busy</c> and nothing has changed.
    /// </summary>
    public TimeSpan PurgeLockTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The longest <see cref="ProcessEvent.PayloadJson"/> <see cref="IProcessEngine.PublishEventAsync"/> accepts, in UTF-8 bytes, from 1 to
    /// 16 MiB (16777216); default 1 MiB (1048576). A longer payload is refused with an <see cref="ArgumentException"/> before it is
    /// parsed, protected or stored: the host keeps a protected copy of it for each instance it reaches.
    /// </summary>
    public int MaxEventPayloadBytes { get; set; } = 1_048_576;

    /// <summary>
    /// The longest <see cref="StartRequest.InputJson"/>, <see cref="ProcessActivation.InputJson"/> and <c>dataJson</c> of
    /// <see cref="IProcessEngine.CompleteTaskAsync"/> the engine accepts, in UTF-8 bytes, from 1 to 16 MiB (16777216); default 1 MiB (1048576).
    /// A longer text is refused with an <see cref="ArgumentException"/> before it is parsed, protected or stored.
    /// </summary>
    public int MaxInputBytes { get; set; } = 1_048_576;

    /// <summary>
    /// The longest <see cref="ProcessEvent.Name"/> and <see cref="ProcessEvent.Correlation"/> <see cref="IProcessEngine.PublishEventAsync"/>
    /// accepts, in characters, from 1 to 1024; default 256. A longer one is refused with an <see cref="ArgumentException"/> before anything is stored.
    /// </summary>
    public int MaxEventKeyLength { get; set; } = 256;

    /// <summary>
    /// The most instances one event may reach through their waits, from 1 to 100000; default 1000. An event that reaches more is refused
    /// with an <see cref="ArgumentException"/> before anything is written (not even its event id), so the publisher can narrow it with a
    /// correlation or the operator can raise the limit. It does not apply to an event for one instance (<see cref="ProcessEvent.InstanceId"/>).
    /// </summary>
    public int MaxEventFanOut { get; set; } = 1000;

    /// <summary>
    /// The most event rows that may wait in the inbox of one instance to be applied by the pump, from 1 to 100000; default 256. When an
    /// instance already holds that many, <see cref="IProcessEngine.PublishEventAsync"/> skips it (it is not queued and not counted) and logs
    /// <c>process.event.dropped_inbox_full</c> with ids only. It applies to events only: the rows the host writes itself are never refused.
    /// </summary>
    public int MaxPendingInboxPerInstance { get; set; } = 256;

    /// <summary>
    /// The most events one instance may hold in the buffer of its state (events that arrived while no step waited for them and that the
    /// definition accepts), from 1 to 10000; default 64. The event that would take the buffer over the limit, or over
    /// <see cref="MaxBufferedEventBytesPerInstance"/>, is not buffered: its inbox row ends Rejected with the code <c>host.inbox.full</c>
    /// and the state is unchanged. Taking a buffered event out is never refused.
    /// </summary>
    public int MaxBufferedEventsPerInstance { get; set; } = 64;

    /// <summary>
    /// The most UTF-8 bytes the buffered events of one instance may hold together (the name, the correlation and the payload text of each),
    /// from 1 to 16 MiB (16777216); default 1 MiB (1048576). See <see cref="MaxBufferedEventsPerInstance"/> for what happens to an event over it.
    /// </summary>
    public int MaxBufferedEventBytesPerInstance { get; set; } = 1_048_576;
}

/// <summary>Validates <see cref="ProcessHostOptions"/> when they are first resolved.</summary>
internal sealed class ProcessHostOptionsValidator : IValidateOptions<ProcessHostOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ProcessHostOptions options)
    {
        var failures = new List<string>();
        if (options.PollInterval <= TimeSpan.Zero)
        {
            failures.Add("ProcessHostOptions.PollInterval must be greater than zero.");
        }

        if (options.BatchSize is < 1 or > 1000)
        {
            failures.Add("ProcessHostOptions.BatchSize must be between 1 and 1000.");
        }

        if (options.MaxConcurrentEffects is < 1 or > 256)
        {
            failures.Add("ProcessHostOptions.MaxConcurrentEffects must be between 1 and 256.");
        }

        if (options.PortTimeout <= TimeSpan.Zero)
        {
            failures.Add("ProcessHostOptions.PortTimeout must be greater than zero.");
        }

        if (options.EffectLease <= options.PortTimeout)
        {
            failures.Add("ProcessHostOptions.EffectLease must be greater than PortTimeout.");
        }

        if (options.ScheduleMisfireGrace < TimeSpan.Zero)
        {
            failures.Add("ProcessHostOptions.ScheduleMisfireGrace must not be negative.");
        }

        if (options.PurgeLockTimeout <= TimeSpan.Zero || options.PurgeLockTimeout > TimeSpan.FromMinutes(5))
        {
            failures.Add("ProcessHostOptions.PurgeLockTimeout must be greater than zero and at most 5 minutes.");
        }

        if (options.MaxEventPayloadBytes is < 1 or > 16 * 1024 * 1024)
        {
            failures.Add("ProcessHostOptions.MaxEventPayloadBytes must be between 1 and 16777216.");
        }

        if (options.MaxInputBytes is < 1 or > 16 * 1024 * 1024)
        {
            failures.Add("ProcessHostOptions.MaxInputBytes must be between 1 and 16777216.");
        }

        if (options.MaxEventKeyLength is < 1 or > 1024)
        {
            failures.Add("ProcessHostOptions.MaxEventKeyLength must be between 1 and 1024.");
        }

        if (options.MaxEventFanOut is < 1 or > 100_000)
        {
            failures.Add("ProcessHostOptions.MaxEventFanOut must be between 1 and 100000.");
        }

        if (options.MaxPendingInboxPerInstance is < 1 or > 100_000)
        {
            failures.Add("ProcessHostOptions.MaxPendingInboxPerInstance must be between 1 and 100000.");
        }

        if (options.MaxBufferedEventsPerInstance is < 1 or > 10_000)
        {
            failures.Add("ProcessHostOptions.MaxBufferedEventsPerInstance must be between 1 and 10000.");
        }

        if (options.MaxBufferedEventBytesPerInstance is < 1 or > 16 * 1024 * 1024)
        {
            failures.Add("ProcessHostOptions.MaxBufferedEventBytesPerInstance must be between 1 and 16777216.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
