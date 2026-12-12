using System.Globalization;
using System.Text;

namespace Synapbiz.Brain.Process;

/// <summary>
/// Text a document author wrote, made safe to put inside a sentence a person, or an assistant, reads. The one place that decides what
/// "one line of plain text" means: every part of Brain that quotes a label, a name or a title of a document goes through <see cref="Line"/>.
/// </summary>
public static class PlainText
{
    /// <summary>
    /// A text as one line of plain text: every control character, line or paragraph separator, bidirectional override and white space becomes
    /// a space, a run of them becomes one space and the ends are trimmed. The words stay as written.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text on one line.</returns>
    public static string Line(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var line = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var character in text)
        {
            if (char.IsControl(character) || char.IsWhiteSpace(character) || character is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'
                || char.GetUnicodeCategory(character) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                pendingSpace = line.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                line.Append(' ');
                pendingSpace = false;
            }

            line.Append(character);
        }

        return line.ToString();
    }
}
