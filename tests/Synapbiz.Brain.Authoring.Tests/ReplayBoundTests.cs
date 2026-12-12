using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Synapbiz.Brain.Process;
using Synapbiz.Brain.Workbench;
using static Synapbiz.Brain.Authoring.Tests.Fixtures;

namespace Synapbiz.Brain.Authoring.Tests;

/// <summary>
/// Scan finding 17, second pass: a workspace file is read only up to the configured document length, the replay budget also bounds the steps of
/// one run (so no number of tests, none included, lets a huge <c>limits.maxSteps</c> through), and the proposal check applies the same budget before it replays.
/// </summary>
public sealed class ReplayBoundTests : IDisposable
{
    private const string NW = "visit.note_wait";

    private readonly Workspace workspace = new();

    public void Dispose() => workspace.Dispose();

    private static IEnumerable<string> ErrorCodes(JsonObject answer) => answer["errors"]!.AsArray().Select(error => error!["code"]!.GetValue<string>());

    private static JsonObject WithoutTests(int maxSteps, bool emptyList)
    {
        var document = Obj(NoteWait);
        var body = (JsonObject)document["body"]!;
        _ = body.Remove("scenarios");
        if (emptyList)
        {
            body["scenarios"] = new JsonArray();
        }

        body["limits"] = new JsonObject { ["maxSteps"] = maxSteps };
        return document;
    }

    private static AuthoringTools ToolsFor(JsonObject flow, AuthoringOptions? options = null) => new(
        new InMemoryAuthoringStore(
            new Dictionary<string, string> { [NW] = flow.ToJsonString() },
            new Dictionary<string, string> { ["visit.note_ready"] = NoteReady, ["intake-routing"] = IntakeRule },
            CatalogJson.Serialize(NoteCatalog())),
        options ?? new AuthoringOptions());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_process_with_no_tests_and_a_step_limit_over_the_budget_does_not_load(bool emptyList)
    {
        var tools = ToolsFor(WithoutTests(1_000_000, emptyList));

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        IsOk(got).Should().BeTrue(got.ToJsonString());
        got["loaded"]!.GetValue<bool>().Should().BeFalse(got.ToJsonString());
        ErrorCodes(got).Should().Contain("authoring.replay.too_large");
    }

    [Fact]
    public void A_process_with_no_tests_and_a_step_limit_at_the_budget_still_loads()
    {
        var tools = ToolsFor(WithoutTests(500_000, emptyList: false));

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        got["loaded"]!.GetValue<bool>().Should().BeTrue(got.ToJsonString());
    }

    [Fact]
    public void A_draft_with_no_tests_and_a_step_limit_over_the_budget_is_not_loaded_and_cannot_be_simulated()
    {
        var (tools, _, _) = Rig();
        var document = WithoutTests(1_000_000, emptyList: false);
        document["version"] = document["version"]!.GetValue<int>() + 1;

        var saved = tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = document });
        var simulated = tools.Invoke("flow_draft_simulate", Obj("""{"id":"visit.note_wait","start":{"at":"2027-01-04T14:00:00Z","input":{"case_ref":"c-1"}}}"""));

        IsOk(saved).Should().BeTrue(saved.ToJsonString());
        saved["loaded"]!.GetValue<bool>().Should().BeFalse();
        ErrorCodes(saved).Should().Contain("authoring.replay.too_large");
        IsOk(simulated).Should().BeFalse(simulated.ToJsonString());
        ErrorCode(simulated).Should().Be("authoring.simulation.draft_not_loaded");
    }

    private static (FlowProposal Proposal, ProcessLoadContext Context) ProposedFlow()
    {
        var (tools, store, _) = Rig();
        var saved = tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = NoteWaitChanged(document => document["version"] = 2) });
        IsOk(saved).Should().BeTrue(saved.ToJsonString());
        IsOk(tools.Invoke("flow_propose", Obj("""{"id":"visit.note_wait","summary":"A second version, same behaviour.","requestedBy":"Front desk lead"}"""))).Should().BeTrue();
        var proposal = FlowProposalJson.Parse(store.ReadProposal(store.ProposalNames.Single())!).Proposal!;
        return (proposal, new ProcessLoadContext(ReferenceDocs.Rules(NW), [NW]));
    }

    [Fact]
    public void The_proposal_check_applies_the_replay_budget_and_does_not_replay_a_document_over_it()
    {
        var (proposal, context) = ProposedFlow();
        var heavy = Obj(proposal.DocumentJson);
        var scenarios = heavy["body"]!["scenarios"]!.AsArray();
        heavy["body"]!["steps"]!["chase_note"]!["on"]!["signed"] = "cancelled";
        var template = scenarios[0]!.DeepClone();
        for (var index = 0; index < 60; index++)
        {
            var copy = (JsonObject)template.DeepClone();
            copy["name"] = "copy " + index;
            scenarios.Add(copy);
        }

        var text = AuthoringJson.Format(heavy);
        var heavyProposal = proposal with { DocumentJson = text, DocumentHash = FlowProposalJson.HashOf(text) };

        var found = FlowProposalCheck.Against(heavyProposal, context, NoteWait, NW).Select(error => error.Code).ToList();
        var within = FlowProposalCheck.Against(heavyProposal, context, NoteWait, NW, new AuthoringOptions { MaxReplayScenarios = 100, MaxReplaySteps = 5_000_000 }).Select(error => error.Code).ToList();

        found.Should().Contain(FlowProposalCheck.ErrorDocument).And.NotContain(FlowProposalCheck.ErrorTests, "a document over the budget is not replayed");
        within.Should().Contain(FlowProposalCheck.ErrorTests, "within the budget the failing test is found as before");
        FlowProposalCheck.Against(proposal, context, NoteWait, NW).Should().BeEmpty();
    }

    [Fact]
    public void A_workspace_file_longer_than_the_document_length_is_refused_before_it_is_read()
    {
        File.WriteAllText(Path.Combine(workspace.Root, "flows", "big.flow.json"), new string(' ', 200_000) + "{}");
        var store = new FileAuthoringStore(workspace.Root, maxDocumentLength: 50_000);

        var refused = () => store.ReadApproved(DocumentKind.Flow, "big.flow");

        refused.Should().Throw<AuthoringStoreException>().Which.TooLargeLimit.Should().Be(50_000);
    }

    [Fact]
    public void A_workspace_file_with_more_characters_than_the_limit_is_refused_even_when_its_bytes_are_few()
    {
        File.WriteAllText(Path.Combine(workspace.Root, "flows", "long.flow.json"), new string('a', 1_001), new UTF8Encoding(false));
        var store = new FileAuthoringStore(workspace.Root, maxDocumentLength: 1_000);

        var refused = () => store.ReadApproved(DocumentKind.Flow, "long.flow");

        refused.Should().Throw<AuthoringStoreException>().Which.TooLargeLimit.Should().Be(1_000);
    }

    [Fact]
    public void A_workspace_file_at_the_document_length_is_read_and_a_wide_text_counts_in_characters()
    {
        var text = new string('é', 1_000);
        File.WriteAllText(Path.Combine(workspace.Root, "flows", "wide.flow.json"), text, new UTF8Encoding(false));
        var store = new FileAuthoringStore(workspace.Root, maxDocumentLength: 1_000);

        store.ReadApproved(DocumentKind.Flow, "wide.flow").Should().Be(text);
    }

    [Theory]
    [InlineData("flows")]
    [InlineData("catalog")]
    public void A_tool_answers_draft_too_large_for_a_workspace_file_over_the_limit(string kind)
    {
        var path = kind == "catalog" ? Path.Combine(workspace.Root, "catalog.json") : Path.Combine(workspace.Root, "flows", "visit.note_wait.json");
        File.WriteAllText(path, new string(' ', 300_000) + "{}");
        var tools = new AuthoringTools(new FileAuthoringStore(workspace.Root, maxDocumentLength: 100_000), new AuthoringOptions { MaxDocumentLength = 100_000 });

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        IsOk(got).Should().BeFalse(got.ToJsonString());
        ErrorCode(got).Should().Be("authoring.draft.too_large");
    }
}
