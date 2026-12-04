using System.Text;
using System.Text.RegularExpressions;

namespace Werkbank.Permissions;

/// <summary>
/// Command lines as the rules see them (plan.md, section 7): whitespace collapsed, split into sub-commands at
/// <c>;</c>, <c>&amp;&amp;</c>, <c>||</c>, <c>|</c>, <c>&amp;</c> and line breaks. Patterns are a convenience, not a
/// security boundary; the sandbox is.
/// </summary>
public static partial class CommandLine
{
    /// <summary>Whitespace runs as one space, trimmed.</summary>
    public static string Normalize(string command) => Whitespace().Replace(command, " ").Trim();

    /// <summary>
    /// Whitespace runs within each line as one space; line breaks, which separate commands, stay. What a session grant
    /// covers: the command as the person saw it, without differences in spacing.
    /// </summary>
    public static string Canonical(string command) =>
        string.Join('\n', command.Split('\n').Select(line => Normalize(line)).Where(line => line.Length > 0));

    /// <summary>Command substitution or process substitution: what runs cannot be seen in the text.</summary>
    public static bool HasSubstitution(string command) =>
        command.Contains("$(", StringComparison.Ordinal) || command.Contains('`', StringComparison.Ordinal)
        || command.Contains("<(", StringComparison.Ordinal) || command.Contains(">(", StringComparison.Ordinal);

    /// <summary>The normalized sub-commands.</summary>
    /// <param name="respectQuotes">Separators inside quotes or after a backslash do not split.</param>
    /// <param name="balanced">False if a quote is not closed (only with <paramref name="respectQuotes"/>).</param>
    public static IReadOnlyList<string> Split(string command, bool respectQuotes, out bool balanced)
    {
        ArgumentNullException.ThrowIfNull(command);

        var parts = new List<string>();
        var current = new StringBuilder();
        char? quote = null;
        for (var index = 0; index < command.Length; index++)
        {
            var character = command[index];
            if (respectQuotes)
            {
                if (quote == '\'')
                {
                    current.Append(character);
                    quote = character == '\'' ? null : quote;
                    continue;
                }

                if (character == '\\' && index + 1 < command.Length)
                {
                    current.Append(character).Append(command[++index]);
                    continue;
                }

                if (quote == '"')
                {
                    current.Append(character);
                    quote = character == '"' ? null : quote;
                    continue;
                }

                if (character is '\'' or '"')
                {
                    quote = character;
                    current.Append(character);
                    continue;
                }
            }

            var next = index + 1 < command.Length ? command[index + 1] : '\0';
            var previous = index > 0 ? command[index - 1] : '\0';
            var separator = character switch
            {
                ';' or '\n' or '\r' => 1,
                '|' => next is '|' or '&' ? 2 : 1,
                // 2>&1, >&2, <&3 and &>file redirect; they do not separate commands.
                '&' when previous is '>' or '<' || next == '>' => 0,
                '&' => next == '&' ? 2 : 1,
                _ => 0,
            };

            if (separator == 0)
            {
                current.Append(character);
                continue;
            }

            Add(parts, current);
            index += separator - 1;
        }

        Add(parts, current);
        balanced = quote is null;
        return parts;
    }

    private static void Add(List<string> parts, StringBuilder current)
    {
        var part = Normalize(current.ToString());
        if (part.Length > 0)
        {
            parts.Add(part);
        }

        current.Clear();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
