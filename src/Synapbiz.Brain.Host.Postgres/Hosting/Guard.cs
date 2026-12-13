using System.Text.Json;

namespace Synapbiz.Brain.Process.Hosting;

/// <summary>Argument checks shared by the engine commands.</summary>
internal static class Guard
{
    internal const int MaxIdLength = 200;

    /// <summary>A tenant id, process id, business key, event id or task id: non-empty, at most 200 characters, with no control character and no unpaired surrogate.</summary>
    internal static void Id(string? value, string name)
    {
        if (value is null)
        {
            throw new ArgumentNullException(name);
        }

        if (value.Length == 0 || value.Length > MaxIdLength)
        {
            throw new ArgumentException("The value must have between 1 and " + MaxIdLength + " characters.", name);
        }

        NoControl(value, name);
    }

    /// <summary>A text that is null or holds no control character and no unpaired surrogate.</summary>
    internal static void NoControl(string? value, string name)
    {
        if (value is not null && HasControlOrBrokenSurrogate(value))
        {
            throw new ArgumentException("The value must not contain control characters or unpaired surrogates.", name);
        }
    }

    // Control characters (C0, DEL and C1), the line and paragraph separators and unpaired surrogates can forge or hide a line in a
    // rendered log, so they are refused wherever an identifier or an event key is accepted.
    private static bool HasControlOrBrokenSurrogate(string value)
    {
        var afterHigh = false;
        foreach (var c in value)
        {
            if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
            {
                return true;
            }

            var low = char.IsLowSurrogate(c);
            if (afterHigh != low)
            {
                // A high surrogate must be followed by a low one, and a low one must follow a high one.
                return true;
            }

            afterHigh = char.IsHighSurrogate(c);
        }

        return afterHigh;
    }

    /// <summary>
    /// The business key of a start a caller asks for: an id that does not start with <see cref="TriggerInputs.ReservedPrefix"/> (after
    /// white space). That prefix belongs to the keys the host makes for a schedule occurrence, whose uniqueness is what keeps one
    /// occurrence one instance: a caller must not be able to hold one of them before the schedule does.
    /// </summary>
    internal static void StartKey(string? value, string name)
    {
        Id(value, name);
        if (value!.AsSpan().TrimStart().StartsWith(TriggerInputs.ReservedPrefix))
        {
            throw new ArgumentException("The value must not start with '" + TriggerInputs.ReservedPrefix + "': that prefix is reserved for the keys the host makes.", name);
        }
    }

    /// <summary>An integer that must lie between two bounds, both included; the name is the one of the offending member (a record member, for a query record).</summary>
    internal static void InRange(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be between " + minimum + " and " + maximum + ".");
        }
    }

    /// <summary>
    /// A text the cockpit queries take as a filter or a key: null is allowed, a control character (the NUL that PostgreSQL cannot
    /// store, a line break, and the rest) is an <see cref="ArgumentException"/>. It does not limit the length and is applied only on
    /// the paths of the cockpit queries.
    /// </summary>
    internal static void NoControlCharacters(string? value, string name)
    {
        if (value is not null && value.Any(char.IsControl))
        {
            throw new ArgumentException("The value must not contain a control character.", name);
        }
    }

    /// <summary>
    /// A text that is at most <paramref name="maxBytes"/> long in UTF-8. It is checked before the text is parsed or copied anywhere, and a
    /// null text is left for the check that follows.
    /// </summary>
    internal static void MaxUtf8Bytes(string? value, int maxBytes, string name)
    {
        // A UTF-16 character is at least one UTF-8 byte, so a text with more characters than the limit is over it without being counted.
        if (value is not null && (value.Length > maxBytes || System.Text.Encoding.UTF8.GetByteCount(value) > maxBytes))
        {
            throw new ArgumentException("The value must not be longer than " + maxBytes + " bytes in UTF-8.", name);
        }
    }

    /// <summary>A text that is null or at most <paramref name="maxLength"/> characters long.</summary>
    internal static void MaxLength(string? value, int maxLength, string name)
    {
        if (value is not null && value.Length > maxLength)
        {
            throw new ArgumentException("The value must not be longer than " + maxLength + " characters.", name);
        }
    }

    /// <summary>A text that must be the text of a JSON object.</summary>
    internal static void JsonObject(string? value, string name)
    {
        if (value is null)
        {
            throw new ArgumentNullException(name);
        }

        if (!IsJsonObject(value))
        {
            throw new ArgumentException("The value must be the text of a JSON object.", name);
        }
    }

    internal static bool IsJsonObject(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            // A text that holds an unpaired surrogate cannot be turned into UTF-8, so it is not the text of any JSON value.
            return false;
        }
    }
}
