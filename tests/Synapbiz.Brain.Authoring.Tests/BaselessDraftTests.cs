using System.Text.Json.Nodes;
using FluentAssertions;
using Synapbiz.Brain.Process;
using Synapbiz.Brain.Workbench;
using static Synapbiz.Brain.Authoring.Tests.Fixtures;

namespace Synapbiz.Brain.Authoring.Tests;

/// <summary>
/// Scan finding 15: a draft first saved while no approved process has its id has no base. When an approved process with that id
/// appears later, the draft must not go on as "a new process": it is not ready and cannot be proposed until it is re-based.
/// </summary>
public sealed class BaselessDraftTests
{
    private const string NW = "visit.note_wait";

    private static ProcessLoadContext Context() => new(ReferenceDocs.Rules(NW), [NW]);

    private static FlowProposal ProposedAgainstABase()
    {
        var (tools, store, _) = Rig();
        var saved = tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = NoteWaitChanged(document => document["version"] = 2) });
        IsOk(saved).Should().BeTrue(saved.ToJsonString());
        var proposed = tools.Invoke("flow_propose", Obj("""{"id":"visit.note_wait","summary":"A second version.","requestedBy":"Front desk lead"}"""));
        IsOk(proposed).Should().BeTrue(proposed.ToJsonString());
        return FlowProposalJson.Parse(store.ReadProposal(store.ProposalNames.Single())!).Proposal!;
    }

    [Fact]
    public void A_proposal_without_a_base_is_inconsistent_when_the_approved_process_is_present()
    {
        var proposal = ProposedAgainstABase() with { BaseVersion = null, BaseContentHash = null };

        var findings = FlowProposalCheck.Against(proposal, Context(), NoteWait);

        findings.Should().Contain(error => error.Code == FlowProposalCheck.ErrorBaseStale && error.Path == "/process/baseContentHash");
    }

    [Fact]
    public void A_proposal_without_a_base_is_consistent_when_no_approved_process_is_known()
    {
        var proposal = ProposedAgainstABase() with { BaseVersion = null, BaseContentHash = null };

        FlowProposalCheck.Against(proposal, Context(), null).Should().NotContain(error => error.Code == FlowProposalCheck.ErrorBaseStale);
    }

    [Fact]
    public void A_draft_saved_without_a_base_is_not_ready_once_an_approved_process_with_its_id_appears()
    {
        var inner = NoteStore();
        var late = new LateFlowStore(inner);
        var tools = new AuthoringTools(late, new AuthoringOptions());
        var saved = tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = NoteWaitChanged(document => document["version"] = 2) });
        IsOk(saved).Should().BeTrue(saved.ToJsonString());
        saved["ready"]!.GetValue<bool>().Should().BeTrue("while nobody approved this id the draft is a new process: " + saved["say"]);
        saved["draft"]!["basedOn"].Should().BeNull();

        late.Appeared = true;
        var again = tools.Invoke("flow_draft_patch", Obj("""{"id":"visit.note_wait","operations":[{"op":"replace","path":"/version","value":3}]}"""));

        IsOk(again).Should().BeTrue(again.ToJsonString());
        again["ready"]!.GetValue<bool>().Should().BeFalse();
        again["readiness"]!["checks"]!.AsArray().Where(check => !check!["passed"]!.GetValue<bool>()).Select(check => check!["code"]!.GetValue<string>())
            .Should().Contain(ReadinessChecks.BaseStale);
        var proposed = tools.Invoke("flow_propose", Obj("""{"id":"visit.note_wait","summary":"A third version","requestedBy":"Nurse Ann"}"""));
        IsOk(proposed).Should().BeFalse();
        ErrorCode(proposed).Should().Be("authoring.proposal.not_ready");
        inner.ProposalNames.Should().BeEmpty();
    }

    [Fact]
    public void Saving_again_with_basedOn_re_bases_the_draft_on_the_approved_process()
    {
        var late = new LateFlowStore(NoteStore());
        var tools = new AuthoringTools(late, new AuthoringOptions());
        IsOk(tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["document"] = NoteWaitChanged(document => document["version"] = 2) })).Should().BeTrue();
        late.Appeared = true;

        var rebased = tools.Invoke("flow_draft_save", new JsonObject { ["id"] = NW, ["basedOn"] = NW, ["document"] = NoteWaitChanged(document => document["version"] = 2) });

        IsOk(rebased).Should().BeTrue(rebased.ToJsonString());
        rebased["ready"]!.GetValue<bool>().Should().BeTrue(rebased["say"]?.ToString());
        rebased["draft"]!["basedOn"]!["id"]!.GetValue<string>().Should().Be(NW);
    }

    // A workspace in which the approved note-wait process shows up only after the test says so.
    private sealed class LateFlowStore(InMemoryAuthoringStore inner) : IAuthoringStore
    {
        public bool Appeared { get; set; }

        public IReadOnlyList<string> ListApproved(DocumentKind kind) => kind == DocumentKind.Flow && !Appeared ? [] : inner.ListApproved(kind);

        public string? ReadApproved(DocumentKind kind, string id) => kind == DocumentKind.Flow && !Appeared ? null : inner.ReadApproved(kind, id);

        public string? ReadCatalog() => inner.ReadCatalog();

        public IReadOnlyList<string> ListDrafts(DocumentKind kind) => inner.ListDrafts(kind);

        public StoredDraft? ReadDraft(DocumentKind kind, string id) => inner.ReadDraft(kind, id);

        public void WriteDraft(DocumentKind kind, string id, StoredDraft draft) => inner.WriteDraft(kind, id, draft);

        public IReadOnlyList<string> ListProposals() => inner.ListProposals();

        public string? ReadProposal(string name) => inner.ReadProposal(name);

        public string WriteProposal(string name, string json) => inner.WriteProposal(name, json);
    }
}
