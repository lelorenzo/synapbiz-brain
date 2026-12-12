using System.Text.Json.Nodes;
using FluentAssertions;
using static Synapbiz.Brain.Authoring.Tests.Fixtures;

namespace Synapbiz.Brain.Authoring.Tests;

/// <summary>
/// Scan finding 17: the size a tool accepts is the same after every write, and what a document makes the tools replay has an upper bound
/// that the host can configure, so that a stored document cannot turn a read into disproportionate work.
/// </summary>
public sealed class ReplayBudgetTests
{
    private const string NW = "visit.note_wait";

    private static JsonObject WithScenarios(int count)
    {
        var document = Obj(NoteWait);
        var scenarios = document["body"]!["scenarios"]!.AsArray();
        var template = scenarios[0]!.DeepClone();
        while (scenarios.Count < count)
        {
            var copy = (JsonObject)template.DeepClone();
            copy["name"] = "copy " + scenarios.Count;
            scenarios.Add(copy);
        }

        return document;
    }

    private static AuthoringTools ToolsFor(JsonObject flow, AuthoringOptions? options = null)
    {
        var store = new InMemoryAuthoringStore(
            new Dictionary<string, string> { [NW] = flow.ToJsonString() },
            new Dictionary<string, string> { ["visit.note_ready"] = NoteReady, ["intake-routing"] = IntakeRule },
            CatalogJson.Serialize(NoteCatalog()));
        return new AuthoringTools(store, options ?? new AuthoringOptions());
    }

    private static IEnumerable<string> ErrorCodes(JsonObject answer) => answer["errors"]!.AsArray().Select(error => error!["code"]!.GetValue<string>());

    [Fact]
    public void Adding_a_scenario_that_makes_the_draft_longer_than_the_limit_is_refused_and_leaves_the_draft_alone()
    {
        var length = AuthoringJson.Format(Obj(NoteWait)).Length;
        var (tools, store, _) = Rig(options: new AuthoringOptions { MaxDocumentLength = length + 50 });
        IsOk(tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = Obj(NoteWait) })).Should().BeTrue();
        var before = store.ReadDraft(DocumentKind.Flow, NW)!.Text;
        var scenario = Obj(Obj(NoteWait)["body"]!["scenarios"]![0]!.ToJsonString());
        scenario["name"] = "one more test with a name that makes the document longer than the limit allows";

        var added = tools.Invoke("flow_draft_add_scenario", new JsonObject { ["id"] = NW, ["scenario"] = scenario });

        IsOk(added).Should().BeFalse(added.ToJsonString());
        ErrorCode(added).Should().Be("authoring.draft.too_large");
        store.ReadDraft(DocumentKind.Flow, NW)!.Text.Should().Be(before);
    }

    [Fact]
    public void Edits_of_a_rule_that_add_up_to_more_than_the_limit_are_refused_and_the_draft_keeps_its_last_state()
    {
        var length = IntakeRule.Length;
        var (tools, store, _) = Rig(options: new AuthoringOptions { MaxDocumentLength = length + 2500 });
        var label = new string('a', 1900);
        var edit = Obj("""{"op":"setRowLabel","row":"urgent-phone","locale":"en","text":"x"}""");
        edit["text"] = label;
        JsonObject Call() => tools.Invoke("rule_draft_edit", new JsonObject { ["id"] = "intake-routing", ["edits"] = new JsonArray(edit.DeepClone()) });

        var answers = Enumerable.Range(0, 30).Select(_ => Call()).ToList();

        IsOk(answers[0]).Should().BeTrue(answers[0].ToJsonString());
        var refused = answers.First(answer => !IsOk(answer));
        ErrorCode(refused).Should().Be("authoring.draft.too_large");
        var stored = store.ReadDraft(DocumentKind.Rule, "intake-routing")!;
        stored.Text.Length.Should().BeLessThanOrEqualTo(length + 2500);
        (stored.EditsJson ?? string.Empty).Length.Should().BeLessThanOrEqualTo(length + 2500);
    }

    [Fact]
    public void A_process_with_more_scenarios_than_the_limit_does_not_load_in_the_tools_and_nothing_is_replayed()
    {
        var tools = ToolsFor(WithScenarios(51));

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        IsOk(got).Should().BeTrue(got.ToJsonString());
        got["loaded"]!.GetValue<bool>().Should().BeFalse();
        ErrorCodes(got).Should().Contain("authoring.replay.too_large");
        got["scenarios"].Should().BeNull();
        got["say"]!.GetValue<string>().Should().NotBeNullOrWhiteSpace().And.NotContain("authoring.replay");
    }

    [Fact]
    public void A_process_at_the_scenario_limit_still_loads_and_is_replayed()
    {
        var tools = ToolsFor(WithScenarios(50), new AuthoringOptions { MaxReplaySteps = 1_000_000 });

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        got["loaded"]!.GetValue<bool>().Should().BeTrue(got.ToJsonString());
        got["scenarios"]!.AsArray().Count.Should().Be(50);
    }

    [Fact]
    public void A_process_whose_step_limit_times_its_scenarios_is_over_the_budget_does_not_load()
    {
        var document = Obj(NoteWait);
        document["body"]!["limits"] = new JsonObject { ["maxSteps"] = 1_000_000 };
        var tools = ToolsFor(document);

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        got["loaded"]!.GetValue<bool>().Should().BeFalse(got.ToJsonString());
        ErrorCodes(got).Should().Contain("authoring.replay.too_large");
    }

    [Fact]
    public void A_process_with_more_scenario_commands_than_the_limit_does_not_load()
    {
        var tools = ToolsFor(Obj(NoteWait), new AuthoringOptions { MaxReplayEvents = 10 });

        var got = tools.Invoke("flow_get", Obj("""{"id":"visit.note_wait"}"""));

        got["loaded"]!.GetValue<bool>().Should().BeFalse(got.ToJsonString());
        ErrorCodes(got).Should().Contain("authoring.replay.too_large");
    }

    [Fact]
    public void A_draft_over_the_budget_is_not_ready_and_is_not_replayed_on_save()
    {
        var (tools, _, _) = Rig(options: new AuthoringOptions { MaxReplayScenarios = 5 });

        var saved = tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = Obj(NoteWait) });

        IsOk(saved).Should().BeTrue(saved.ToJsonString());
        saved["loaded"]!.GetValue<bool>().Should().BeFalse();
        saved["ready"]!.GetValue<bool>().Should().BeFalse();
        ErrorCodes(saved).Should().Contain("authoring.replay.too_large");
    }
}
