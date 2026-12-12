using FluentAssertions;
using static Synapbiz.Brain.Authoring.Tests.Fixtures;

namespace Synapbiz.Brain.Authoring.Tests;

/// <summary>The limits of <see cref="AuthoringOptions"/> are checked when the tools are created, the way the host options are checked when they are first resolved.</summary>
public sealed class OptionsTests
{
    public static TheoryData<string, AuthoringOptions> Invalid => new()
    {
        { "MaxSimulations", new AuthoringOptions { MaxSimulations = 0 } },
        { "MaxSimulations", new AuthoringOptions { MaxSimulations = 1_001 } },
        { "SimulationLifetime", new AuthoringOptions { SimulationLifetime = TimeSpan.Zero } },
        { "SimulationLifetime", new AuthoringOptions { SimulationLifetime = TimeSpan.FromDays(1) + TimeSpan.FromTicks(1) } },
        { "MaxDocumentLength", new AuthoringOptions { MaxDocumentLength = 0 } },
        { "MaxDocumentLength", new AuthoringOptions { MaxDocumentLength = -5 } },
        { "MaxDocumentLength", new AuthoringOptions { MaxDocumentLength = 16_777_217 } },
        { "MaxReplayScenarios", new AuthoringOptions { MaxReplayScenarios = 0 } },
        { "MaxReplayScenarios", new AuthoringOptions { MaxReplayScenarios = 1_001 } },
        { "MaxReplayEvents", new AuthoringOptions { MaxReplayEvents = 0 } },
        { "MaxReplayEvents", new AuthoringOptions { MaxReplayEvents = 100_001 } },
        { "MaxReplaySteps", new AuthoringOptions { MaxReplaySteps = 0 } },
        { "MaxReplaySteps", new AuthoringOptions { MaxReplaySteps = int.MaxValue } },
        { "Clock", new AuthoringOptions { Clock = null! } },
    };

    public static TheoryData<AuthoringOptions> Valid => new()
    {
        new AuthoringOptions(),
        new AuthoringOptions { MaxSimulations = 1, SimulationLifetime = TimeSpan.FromTicks(1), MaxDocumentLength = 1, MaxReplayScenarios = 1, MaxReplayEvents = 1, MaxReplaySteps = 1 },
        new AuthoringOptions { MaxSimulations = 1_000, SimulationLifetime = TimeSpan.FromDays(1), MaxDocumentLength = 16_777_216, MaxReplayScenarios = 1_000, MaxReplayEvents = 100_000, MaxReplaySteps = 10_000_000 },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void A_limit_outside_its_range_is_refused_when_the_tools_are_created_and_the_message_names_the_member(string member, AuthoringOptions options)
    {
        var act = () => new AuthoringTools(NoteStore(), options);

        act.Should().Throw<ArgumentException>().Which.Message.Should().Contain("AuthoringOptions." + member);
    }

    [Theory]
    [MemberData(nameof(Valid))]
    public void The_defaults_and_the_ends_of_every_range_are_accepted(AuthoringOptions options)
    {
        var act = () => new AuthoringTools(NoteStore(), options);

        act.Should().NotThrow();
        options.Problems().Should().BeEmpty();
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var problems = new AuthoringOptions { MaxSimulations = 0, MaxDocumentLength = 0, MaxReplaySteps = 0 }.Problems();

        problems.Should().HaveCount(3).And.OnlyContain(problem => problem.StartsWith("AuthoringOptions.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_workspace_folder_refuses_a_document_length_outside_the_range_of_the_option()
    {
        using var workspace = new Workspace();

        ((Action)(() => _ = new FileAuthoringStore(workspace.Root, 0))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new FileAuthoringStore(workspace.Root, 16_777_217))).Should().Throw<ArgumentOutOfRangeException>();
    }
}
