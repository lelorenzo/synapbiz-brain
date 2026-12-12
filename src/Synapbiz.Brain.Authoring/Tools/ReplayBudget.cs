using System.Text.Json.Nodes;
using Synapbiz.Brain.Spec;

namespace Synapbiz.Brain.Authoring;

/// <summary>
/// What a process document may make the tools replay: its embedded scenarios are played whenever it is read, described or analysed, and a
/// document can declare a million steps and any number of scenarios and commands. The limits are those of <see cref="AuthoringOptions"/>.
/// </summary>
internal static class ReplayBudget
{
    /// <summary>The code of the error that stands in for a document the tools will not replay.</summary>
    internal const string ErrorCode = "authoring.replay.too_large";

    // The limit of steps a document gets when it declares none (<c>limits.maxSteps</c> of the format).
    private const long DefaultMaxSteps = 10_000;

    /// <summary>
    /// The error for a document whose replay is over a limit; null when it is within all of them. The step limit of the document bounds one run
    /// by itself (a simulation may enter that many steps whatever the number of tests, none included), and again times the number of tests.
    /// </summary>
    /// <param name="text">The document text.</param>
    /// <param name="options">The limits.</param>
    internal static BrainSpecError? Exceeded(string text, AuthoringOptions options)
    {
        if (AuthoringJson.TryObject(text)?["body"] is not JsonObject body)
        {
            return null;
        }

        var scenarios = body["scenarios"] as JsonArray ?? [];
        var events = scenarios.Sum(scenario => (scenario as JsonObject)?["events"] is JsonArray list ? (long)list.Count : 0);
        var maxSteps = AuthoringJson.Whole((body["limits"] as JsonObject)?["maxSteps"]) ?? DefaultMaxSteps;
        if (maxSteps <= options.MaxReplaySteps && scenarios.Count <= options.MaxReplayScenarios && events <= options.MaxReplayEvents && scenarios.Count * maxSteps <= options.MaxReplaySteps)
        {
            return null;
        }

        return new BrainSpecError(
            ErrorCode,
            maxSteps > options.MaxReplaySteps ? "/body/limits/maxSteps" : "/body/scenarios",
            "The tests of the document are too many, or its step limit is too high, for the tools to replay them.",
            "Las pruebas del documento son demasiadas, o su límite de pasos es demasiado alto, para que las herramientas las repitan.",
            FixHints.For(ErrorCode) ?? string.Empty);
    }
}
