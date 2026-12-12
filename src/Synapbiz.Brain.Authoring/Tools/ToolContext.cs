using System.Text.Json.Nodes;
using Synapbiz.Brain.Process;
using Synapbiz.Brain.Spec;
using Synapbiz.Brain.Workbench;

namespace Synapbiz.Brain.Authoring;

/// <summary>Settings of a set of tools that a host may change; every member has a working default.</summary>
public sealed record AuthoringOptions
{
    /// <summary>The clock for session expiry and for the time a proposal carries. The library never reads the machine clock itself.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>How long a simulation lives without being used.</summary>
    public TimeSpan SimulationLifetime { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>How many simulations may live at once.</summary>
    public int MaxSimulations { get; init; } = 20;

    /// <summary>The value <see cref="MaxDocumentLength"/> has when a host does not set it.</summary>
    public const int DefaultMaxDocumentLength = 1_000_000;

    /// <summary>The largest document text a tool accepts, in characters. A <see cref="FileAuthoringStore"/> opened with the same value refuses to read a longer file.</summary>
    public int MaxDocumentLength { get; init; } = DefaultMaxDocumentLength;

    /// <summary>The most embedded scenarios a process may have for its tests to be replayed; a document with more does not load in the tools.</summary>
    public int MaxReplayScenarios { get; init; } = 50;

    /// <summary>The most scenario commands (<c>events</c>), counted over all the scenarios of a process, that are replayed for it.</summary>
    public int MaxReplayEvents { get; init; } = 1_000;

    /// <summary>
    /// The most steps a replay of all the scenarios of a process may enter, taken as the number of scenarios times the <c>limits.maxSteps</c>
    /// of the document (10000 when it has none): the bound a scenario that loops would reach. It also bounds a single run: a <c>limits.maxSteps</c>
    /// over it does not load whatever the number of tests, so a simulation cannot be asked for more. A process over it does not load in the tools.
    /// </summary>
    public int MaxReplaySteps { get; init; } = 500_000;

    /// <summary>
    /// Where the tokens of simulation sessions come from: a function that returns a new unguessable text of at most 36 characters on every call.
    /// The library never uses <c>Random</c> or <c>Guid</c> itself; the MCP adapter supplies a cryptographic source. When null, tokens are the
    /// plain numbered <c>sim-1</c>, <c>sim-2</c>, which is only fit for tests and for a program that serves one trusted person.
    /// </summary>
    public Func<string>? SessionIds { get; init; }

    /// <summary>
    /// What is wrong with these settings, one sentence each naming the member, the way the host options are validated when first resolved:
    /// the clock is not null, <see cref="MaxSimulations"/> is 1 to 1000, <see cref="SimulationLifetime"/> is above zero and at most one day,
    /// <see cref="MaxDocumentLength"/> is 1 to 16777216, <see cref="MaxReplayScenarios"/> is 1 to 1000, <see cref="MaxReplayEvents"/> is 1 to
    /// 100000 and <see cref="MaxReplaySteps"/> is 1 to 10000000. Empty when every limit is fine; <see cref="AuthoringTools"/> refuses to be created otherwise.
    /// </summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (Clock is null)
        {
            problems.Add("AuthoringOptions.Clock must not be null.");
        }

        if (MaxSimulations is < 1 or > 1_000)
        {
            problems.Add("AuthoringOptions.MaxSimulations must be between 1 and 1000.");
        }

        if (SimulationLifetime <= TimeSpan.Zero || SimulationLifetime > TimeSpan.FromDays(1))
        {
            problems.Add("AuthoringOptions.SimulationLifetime must be greater than zero and at most one day.");
        }

        if (MaxDocumentLength is < 1 or > MaxDocumentLengthCeiling)
        {
            problems.Add("AuthoringOptions.MaxDocumentLength must be between 1 and 16777216.");
        }

        if (MaxReplayScenarios is < 1 or > 1_000)
        {
            problems.Add("AuthoringOptions.MaxReplayScenarios must be between 1 and 1000.");
        }

        if (MaxReplayEvents is < 1 or > 100_000)
        {
            problems.Add("AuthoringOptions.MaxReplayEvents must be between 1 and 100000.");
        }

        if (MaxReplaySteps is < 1 or > 10_000_000)
        {
            problems.Add("AuthoringOptions.MaxReplaySteps must be between 1 and 10000000.");
        }

        return problems;
    }

    /// <summary>The largest value <see cref="MaxDocumentLength"/> may have (16 Mi characters).</summary>
    internal const int MaxDocumentLengthCeiling = 16_777_216;
}

/// <summary>An approved or draft rule as loaded: its text, the rule and the loader errors.</summary>
/// <param name="Id">The id.</param>
/// <param name="Text">The document text.</param>
/// <param name="Rule">The loaded rule; null when the loader refused the document.</param>
/// <param name="Errors">The loader errors.</param>
internal sealed record LoadedRule(string Id, string Text, BrainRule? Rule, IReadOnlyList<BrainSpecError> Errors);

/// <summary>An approved flow as loaded.</summary>
/// <param name="Id">The id.</param>
/// <param name="Text">The document text.</param>
/// <param name="Process">The loaded process; null when the loader refused the document.</param>
/// <param name="Errors">The loader errors.</param>
internal sealed record LoadedFlow(string Id, string Text, BrainProcess? Process, IReadOnlyList<BrainSpecError> Errors);

/// <summary>What every tool of one set shares: the workspace, the options and the simulation sessions.</summary>
internal sealed class ToolContext
{
    internal ToolContext(IAuthoringStore store, AuthoringOptions options)
    {
        Store = store;
        Options = options;
        Sessions = new SimulationSessions(options.Clock, options.SimulationLifetime, options.MaxSimulations, options.SessionIds);
    }

    /// <summary>Held for the whole of a tool call, so calls run one at a time and a call reads what the one before it wrote.</summary>
    internal object Gate { get; } = new();

    internal IAuthoringStore Store { get; }

    internal AuthoringOptions Options { get; }

    internal SimulationSessions Sessions { get; }

    /// <summary>The catalog of the workspace: unrestricted when it has none; null with a refusal when its file is not valid.</summary>
    internal AuthoringCatalog? Catalog(WorkbenchLocale locale, out JsonObject? refusal)
    {
        refusal = null;
        var text = Store.ReadCatalog();
        if (text is null)
        {
            return AuthoringCatalog.Unrestricted;
        }

        var parsed = CatalogJson.Parse(text);
        if (parsed.Catalog is { } catalog)
        {
            return catalog;
        }

        var first = parsed.Errors[0];
        refusal = Results.Refuse(locale, "catalog.invalid", [("detail", first.Message)], "The catalog file of the workspace is not valid (" + first.Code + " at " + first.Path + "): " + first.Message + " The host must fix it.");
        return null;
    }

    internal IReadOnlyList<LoadedRule> ApprovedRules(AuthoringCatalog catalog)
    {
        var contracts = catalog.Contracts;
        return [.. Store.ListApproved(DocumentKind.Rule).Select(id => LoadRule(id, Store.ReadApproved(DocumentKind.Rule, id) ?? string.Empty, contracts))];
    }

    internal static LoadedRule LoadRule(string id, string text, IReadOnlyCollection<BrainContract> contracts)
    {
        var loaded = BrainRuleLoader.Load(text, contracts);
        return new LoadedRule(id, text, loaded.Rule, loaded.Errors);
    }

    /// <summary>The load context a flow is judged in: the approved rules that load, and the ids of every approved and draft flow as known children.</summary>
    internal ProcessLoadContext FlowContext(AuthoringCatalog catalog, params string[] extraIds)
    {
        var rules = ApprovedRules(catalog).Select(item => item.Rule).OfType<BrainRule>().ToList();
        var ids = Store.ListApproved(DocumentKind.Flow).Concat(Store.ListDrafts(DocumentKind.Flow)).Concat(extraIds).Distinct(StringComparer.Ordinal).ToList();
        return new ProcessLoadContext(rules, ids);
    }

    /// <summary>
    /// Loads a process document. A document whose scenarios the tools would replay beyond the limits of the options does not load: it
    /// comes back with <see cref="ReplayBudget.ErrorCode"/> as its one error, so that nothing replays it.
    /// </summary>
    internal BrainProcessLoadResult LoadFlow(string text, ProcessLoadContext loadContext)
    {
        var loaded = BrainProcessLoader.Load(text, loadContext);
        return loaded.Process is not null && ReplayBudget.Exceeded(text, Options) is { } over ? new BrainProcessLoadResult(null, [over]) : loaded;
    }

    internal IReadOnlyList<LoadedFlow> ApprovedFlows(AuthoringCatalog catalog)
    {
        var context = FlowContext(catalog);
        return [.. Store.ListApproved(DocumentKind.Flow).Select(id =>
        {
            var text = Store.ReadApproved(DocumentKind.Flow, id) ?? string.Empty;
            var loaded = LoadFlow(text, context);
            return new LoadedFlow(id, text, loaded.Process, loaded.Errors);
        })];
    }

    internal LoadedFlow? ApprovedFlow(AuthoringCatalog catalog, string id)
    {
        var text = Store.ReadApproved(DocumentKind.Flow, id);
        if (text is null)
        {
            return null;
        }

        var loaded = LoadFlow(text, FlowContext(catalog));
        return new LoadedFlow(id, text, loaded.Process, loaded.Errors);
    }

    internal LoadedRule? ApprovedRule(AuthoringCatalog catalog, string id)
    {
        var text = Store.ReadApproved(DocumentKind.Rule, id);
        return text is null ? null : LoadRule(id, text, catalog.Contracts);
    }
}
