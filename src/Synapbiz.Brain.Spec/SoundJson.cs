using System.Text;
using System.Text.Json;

namespace Synapbiz.Brain.Spec;

/// <summary>The eager I-JSON soundness scan shared by the spec parsers and the process model.</summary>
internal static class SoundJson
{
    // Duplicate member names and unreadable strings are not valid input anywhere. They are found eagerly, at every depth, so that no
    // later access can throw: the member names of a parsed object are indexed lazily, and a string that holds an unpaired surrogate
    // (the escape \ud800 on its own) only throws when it is read.
    internal static bool IsSound(string text)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(text));
        var objects = new Stack<HashSet<string>>();
        try
        {
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        objects.Push(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.EndObject:
                        objects.Pop();
                        break;
                    case JsonTokenType.PropertyName when !objects.Peek().Add(reader.GetString()!):
                        return false;
                    case JsonTokenType.String:
                        _ = reader.GetString();
                        break;
                    default:
                        break;
                }
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return false;
        }

        return true;
    }
}
