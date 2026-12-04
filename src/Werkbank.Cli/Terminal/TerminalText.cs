using System.Globalization;
using System.Text;

namespace Werkbank.Cli.Terminal;

/// <summary>
/// Cleans text of the model and the tools before it reaches the terminal (spec AK-1.5, plan.md, section 6, «Täuschung
/// im Terminal»). Line feeds and tabs stay; carriage returns are dropped, so no line can be overwritten; every other
/// control character, ESC included, becomes visible, so no escape sequence (OSC 52, window title, colours, cursor) can
/// act. Invisible format characters (bidi, zero width, soft hyphen) become visible too, at the price of joined emoji. The cleaning looks at one character at a time and keeps no
/// state, so a sequence split across two stream deltas is caught as well. The result is plain text, never markup.
/// </summary>
public static class TerminalText
{
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text) || !NeedsCleaning(text))
        {
            return text ?? string.Empty;
        }

        var builder = new StringBuilder(text.Length + 16);
        foreach (var character in text)
        {
            Append(builder, character);
        }

        return builder.ToString();
    }

    private static bool NeedsCleaning(string text)
    {
        foreach (var character in text)
        {
            if (character is not ('\n' or '\t') && IsSuspicious(character))
            {
                return true;
            }
        }

        return false;
    }

    private static void Append(StringBuilder builder, char character)
    {
        switch (character)
        {
            case '\n' or '\t':
                builder.Append(character);
                break;
            case '\r':
                break;
            case < ' ':
                // Control Pictures block: ESC becomes ␛, NUL ␀, BEL ␇ and so on.
                builder.Append((char)(0x2400 + character));
                break;
            case '\u007f':
                builder.Append('\u2421');
                break;
            default:
                if (IsSuspicious(character))
                {
                    builder.Append("<U+").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture)).Append('>');
                }
                else
                {
                    builder.Append(character);
                }

                break;
        }
    }

    /// <summary>Control characters (C0, DEL, C1), invisible format characters (bidi, zero width, soft hyphen, BOM) and line separators.</summary>
    private static bool IsSuspicious(char character) =>
        char.GetUnicodeCategory(character)
            is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
