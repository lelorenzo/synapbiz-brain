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
    /// A text as one line of plain text. Every control character, line or paragraph separator and white space becomes a space, a run of
    /// them becomes one space and the ends are trimmed. Every format character (Unicode category Cf: zero-width and word-joining marks,
    /// the byte-order mark, left-to-right and right-to-left marks, bidirectional embeddings, overrides and isolates, the soft hyphen) and
    /// every tag character (U+E0000 to U+E007F) is removed: none of them shows, so none can hide a word or reorder what is shown.
    /// The words stay as written.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text on one line.</returns>
    public static string Line(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var line = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsInvisible(rune))
            {
                continue;
            }

            if (IsSpacing(rune))
            {
                pendingSpace = line.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                line.Append(' ');
                pendingSpace = false;
            }

            line.Append(rune.ToString());
        }

        return line.ToString();
    }

    private static bool IsInvisible(Rune rune) =>
        rune.Value is >= 0xE0000 and <= 0xE007F || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format;

    private static bool IsSpacing(Rune rune) =>
        Rune.IsControl(rune) || Rune.IsWhiteSpace(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
