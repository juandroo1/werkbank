using System.Text.RegularExpressions;

namespace Werkbank.Tools.Files;

/// <summary>
/// The patterns of one ignore file (<c>.gitignore</c> or <c>.git/info/exclude</c>), following the Git documentation:
/// comments, <c>!</c> to re-include, a trailing <c>/</c> for directories only, a <c>/</c> at the start or in the
/// middle anchors the pattern to the directory of the file, otherwise it matches at any depth below it. The global
/// Git configuration of the host is not read, so the result does not depend on the machine.
/// </summary>
public sealed class GitIgnore
{
    private static readonly RegexOptions Options =
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | (OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);

    private readonly List<Rule> rules;

    private GitIgnore(string baseDirectory, List<Rule> rules)
    {
        BaseDirectory = baseDirectory;
        this.rules = rules;
    }

    /// <summary>Directory of the ignore file relative to the workspace, with <c>/</c>; empty for the root.</summary>
    public string BaseDirectory { get; }

    /// <param name="baseDirectory">Directory the patterns are relative to, relative to the workspace.</param>
    /// <param name="content">Content of the ignore file.</param>
    public static GitIgnore Parse(string baseDirectory, string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var rules = new List<Rule>();
        foreach (var rawLine in content.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = TrimTrailingSpaces(rawLine);
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var negated = line[0] == '!';
            if (negated || line.StartsWith(@"\!", StringComparison.Ordinal) || line.StartsWith(@"\#", StringComparison.Ordinal))
            {
                line = line[1..];
            }

            var directoryOnly = line.EndsWith('/');
            line = line.TrimEnd('/');
            if (line.Length == 0)
            {
                continue;
            }

            var anchored = line.Contains('/', StringComparison.Ordinal);
            line = line.TrimStart('/');
            var body = Glob.ToRegex(line);
            var regex = new Regex(anchored ? $"^{body}$" : $"^(?:.*/)?{body}$", Options);
            rules.Add(new Rule(regex, negated, directoryOnly));
        }

        return new GitIgnore(baseDirectory, rules);
    }

    /// <summary>The verdict of this file for a path: ignored, re-included, or no pattern matches (null).</summary>
    /// <param name="relativePath">Path relative to the workspace, with <c>/</c>.</param>
    /// <param name="isDirectory">Whether the path is a directory.</param>
    public bool? Match(string relativePath, bool isDirectory)
    {
        string inner;
        if (BaseDirectory.Length == 0)
        {
            inner = relativePath;
        }
        else if (relativePath.StartsWith(BaseDirectory + "/", StringComparison.Ordinal))
        {
            inner = relativePath[(BaseDirectory.Length + 1)..];
        }
        else
        {
            return null;
        }

        for (var index = rules.Count - 1; index >= 0; index--)
        {
            var rule = rules[index];
            if ((!rule.DirectoryOnly || isDirectory) && rule.Regex.IsMatch(inner))
            {
                return !rule.Negated;
            }
        }

        return null;
    }

    /// <summary>Whether a path is ignored: the last matching pattern wins; files closer to the path come later.</summary>
    /// <param name="files">Ignore files from the lowest to the highest precedence.</param>
    /// <param name="relativePath">Path relative to the workspace, with <c>/</c>.</param>
    /// <param name="isDirectory">Whether the path is a directory.</param>
    public static bool IsIgnored(IReadOnlyList<GitIgnore> files, string relativePath, bool isDirectory)
    {
        for (var index = files.Count - 1; index >= 0; index--)
        {
            if (files[index].Match(relativePath, isDirectory) is { } verdict)
            {
                return verdict;
            }
        }

        return false;
    }

    /// <summary>Trailing spaces are ignored unless escaped with a backslash.</summary>
    private static string TrimTrailingSpaces(string line)
    {
        var end = line.Length;
        while (end > 0 && line[end - 1] == ' ' && (end < 2 || line[end - 2] != '\\'))
        {
            end--;
        }

        return line[..end];
    }

    private sealed record Rule(Regex Regex, bool Negated, bool DirectoryOnly);
}
