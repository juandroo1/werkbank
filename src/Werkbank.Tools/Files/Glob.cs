using System.Text;
using System.Text.RegularExpressions;

namespace Werkbank.Tools.Files;

/// <summary>
/// A glob pattern for paths relative to a directory, with <c>/</c> as separator: <c>*</c> and <c>?</c> within one
/// directory, <c>**</c> across directories, character classes <c>[abc]</c>, <c>[a-z]</c>, <c>[!abc]</c> and
/// <c>\</c> to escape. Case is ignored on Windows, as Git does there by default.
/// </summary>
public sealed class Glob
{
    private static readonly RegexOptions Options =
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | (OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);

    private readonly Regex regex;

    private Glob(string pattern, Regex regex)
    {
        Pattern = pattern;
        this.regex = regex;
    }

    public string Pattern { get; }

    public static Glob Parse(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return new Glob(pattern, new Regex($"^{ToRegex(pattern)}$", Options));
    }

    /// <param name="relativePath">Path relative to the directory of the pattern, with <c>/</c>.</param>
    public bool IsMatch(string relativePath) => regex.IsMatch(relativePath);

    /// <summary>The pattern as a regular expression without anchors.</summary>
    internal static string ToRegex(string pattern)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < pattern.Length; index++)
        {
            var character = pattern[index];
            switch (character)
            {
                case '*' when At(pattern, index + 1) == '*':
                    var startOfSegment = index == 0 || pattern[index - 1] == '/';
                    var endOfSegment = index + 2 >= pattern.Length || pattern[index + 2] == '/';
                    if (startOfSegment && endOfSegment)
                    {
                        if (index + 2 >= pattern.Length)
                        {
                            builder.Append(".*");
                            index++;
                        }
                        else
                        {
                            // "**/" matches zero or more directories.
                            builder.Append("(?:.*/)?");
                            index += 2;
                        }
                    }
                    else
                    {
                        builder.Append("[^/]*");
                        index++;
                    }

                    break;
                case '*':
                    builder.Append("[^/]*");
                    break;
                case '?':
                    builder.Append("[^/]");
                    break;
                case '[' when ClassEnd(pattern, index) is var end and > 0:
                    builder.Append(CharacterClass(pattern[(index + 1)..end]));
                    index = end;
                    break;
                case '\\' when index + 1 < pattern.Length:
                    builder.Append(Regex.Escape(pattern[++index].ToString()));
                    break;
                default:
                    builder.Append(Regex.Escape(character.ToString()));
                    break;
            }
        }

        return builder.ToString();
    }

    private static char? At(string text, int index) => index < text.Length ? text[index] : null;

    /// <summary>Index of the <c>]</c> that closes the class at <paramref name="start"/>, or -1 (then <c>[</c> is literal).</summary>
    private static int ClassEnd(string pattern, int start)
    {
        var index = start + 1;
        if (At(pattern, index) is '!' or '^')
        {
            index++;
        }

        if (At(pattern, index) == ']')
        {
            index++;
        }

        for (; index < pattern.Length; index++)
        {
            if (pattern[index] == ']')
            {
                return index;
            }

            if (pattern[index] == '/')
            {
                return -1;
            }
        }

        return -1;
    }

    private static string CharacterClass(string content)
    {
        var builder = new StringBuilder("[");
        var index = 0;
        if (content.Length > 0 && content[0] is '!' or '^')
        {
            builder.Append('^');
            index = 1;
        }

        var first = index;
        for (; index < content.Length; index++)
        {
            var character = content[index];
            var literalDash = character == '-' && (index == first || index == content.Length - 1);
            builder.Append(character is '\\' or '[' or ']' or '^' || literalDash ? "\\" + character : character.ToString());
        }

        // A class never matches the separator.
        return builder.Append("-[/]]").ToString();
    }
}
