using System.Text;
using System.Text.RegularExpressions;

namespace Werkbank.Architecture.Tests;

/// <summary>Relative links in README.md and docs/ point to files, folders and headings that exist (plan.md, decision log 2026-12-06).</summary>
public sealed class DocumentationLinkTests
{
    [Fact]
    public void Readme_and_docs_have_no_broken_links()
    {
        var documents = new[] { "README.md" }
            .Concat(Directory.EnumerateFiles(Repository.PathOf("docs"), "*.md")
                .Select(path => "docs/" + Path.GetFileName(path)))
            .ToList();

        Assert.Contains("docs/usage.md", documents);
        Assert.Contains("docs/bench.md", documents);

        var broken = documents
            .SelectMany(document => MarkdownLinks.Broken(document, Repository.ReadText(document), Exists, Repository.ReadText))
            .ToList();

        Assert.Empty(broken);
    }

    [Fact]
    public void A_missing_file_is_reported()
    {
        var broken = MarkdownLinks.Broken("README.md", "See [usage](docs/missing.md).", path => path == "docs/usage.md", Unreadable);

        Assert.Equal(["README.md: docs/missing.md"], broken);
    }

    [Fact]
    public void Links_resolve_against_the_folder_of_the_document()
    {
        var files = new Dictionary<string, string> { ["README.md"] = "# Werkbank\n", ["prompts"] = "" };

        Assert.Empty(MarkdownLinks.Broken("docs/usage.md", "[back](../README.md) and [prompts](../prompts/)", files.ContainsKey, path => files[path]));
        Assert.Equal(["docs/usage.md: README.md"], MarkdownLinks.Broken("docs/usage.md", "[wrong](README.md)", files.ContainsKey, path => files[path]));
    }

    [Fact]
    public void A_link_out_of_the_repository_is_reported()
    {
        var broken = MarkdownLinks.Broken("docs/usage.md", "[outside](../../secret.md)", _ => true, Unreadable);

        Assert.Equal(["docs/usage.md: ../../secret.md"], broken);
    }

    [Fact]
    public void A_missing_heading_is_reported()
    {
        var files = new Dictionary<string, string> { ["README.md"] = "# Werkbank\n\n## Sicherheit\n\n### Schlussvergleich auf `test` (Task 5.3)\n" };
        const string text = "[a](../README.md#sicherheit) [b](../README.md#schlussvergleich-auf-test-task-53) [c](../README.md#ergebnisse)";

        Assert.Equal(["docs/bench.md: ../README.md#ergebnisse"], MarkdownLinks.Broken("docs/bench.md", text, files.ContainsKey, path => files[path]));
    }

    [Fact]
    public void An_anchor_in_the_same_document_is_checked()
    {
        const string text = "## Kurzfassung\n\n[ok](#kurzfassung) [missing](#ergebnisse)\n\n## Erkenntnisse zum Harness-Design\n\n[ok](#erkenntnisse-zum-harness-design)";

        Assert.Equal(["README.md: #ergebnisse"], MarkdownLinks.Broken("README.md", text, _ => false, Unreadable));
    }

    [Fact]
    public void Web_links_and_code_blocks_are_ignored()
    {
        const string text = "[CI](https://github.com/x/y) [mail](mailto:a@b.c)\n\n```\n[not a link](missing.md)\n```\n\n`[inline](missing.md)`";

        Assert.Empty(MarkdownLinks.Broken("README.md", text, _ => false, Unreadable));
    }

    [Fact]
    public void Images_are_checked_like_links()
    {
        var broken = MarkdownLinks.Broken("README.md", "![chart](bench/reports/missing.svg)", _ => false, Unreadable);

        Assert.Equal(["README.md: bench/reports/missing.svg"], broken);
    }

    private static bool Exists(string path) => File.Exists(Repository.PathOf(path)) || Directory.Exists(Repository.PathOf(path));

    private static string Unreadable(string path) => throw new InvalidOperationException($"{path} should not be read.");
}

/// <summary>Finds relative Markdown links whose file, folder or heading does not exist.</summary>
internal static partial class MarkdownLinks
{
    /// <param name="document">Path of the document relative to the repository root, with forward slashes.</param>
    /// <param name="exists">Whether a file or folder exists, relative to the repository root.</param>
    /// <param name="read">Reads a Markdown file relative to the repository root.</param>
    /// <returns>One entry per broken link: <c>document: target</c>.</returns>
    public static IReadOnlyList<string> Broken(string document, string markdown, Func<string, bool> exists, Func<string, string> read)
    {
        var broken = new List<string>();
        foreach (var target in Targets(markdown))
        {
            if (!IsValid(document, markdown, target, exists, read))
            {
                broken.Add($"{document}: {target}");
            }
        }

        return broken;
    }

    /// <summary>GitHub's anchors of all headings outside code blocks; inline code in a heading counts as text.</summary>
    public static IReadOnlySet<string> Anchors(string markdown) =>
        WithoutCode(markdown, keepInlineCode: true)
            .Split('\n')
            .Where(line => line.StartsWith('#'))
            .Select(line => Slug(line.TrimStart('#').Trim()))
            .ToHashSet(StringComparer.Ordinal);

    private static bool IsValid(string document, string markdown, string target, Func<string, bool> exists, Func<string, string> read)
    {
        var hash = target.IndexOf('#', StringComparison.Ordinal);
        var path = hash < 0 ? target : target[..hash];
        var anchor = hash < 0 ? null : target[(hash + 1)..];

        if (path.Length == 0)
        {
            return anchor is not null && Anchors(markdown).Contains(anchor);
        }

        var resolved = Resolve(document, path);
        if (resolved is null || !exists(resolved))
        {
            return false;
        }

        return anchor is null || (resolved.EndsWith(".md", StringComparison.Ordinal) && Anchors(read(resolved)).Contains(anchor));
    }

    private static string? Resolve(string document, string path)
    {
        var segments = new List<string>(document.Split('/')[..^1]);
        foreach (var segment in path.Split('/'))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }

    private static IEnumerable<string> Targets(string markdown) =>
        LinkPattern().Matches(WithoutCode(markdown, keepInlineCode: false))
            .Select(match => match.Groups["target"].Value)
            .Where(target => !target.Contains(':', StringComparison.Ordinal));

    private static string WithoutCode(string markdown, bool keepInlineCode)
    {
        var text = new StringBuilder();
        var fenced = false;
        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
                text.Append('\n');
                continue;
            }

            var kept = keepInlineCode ? line : InlineCode().Replace(line, InlineCodeOutsideLinks);
            text.Append(fenced ? string.Empty : kept).Append('\n');
        }

        return text.ToString();
    }

    // Inline code is removed, except as the text of a link such as [`plan.md`](specs/plan.md), which stays a link.
    private static string InlineCodeOutsideLinks(Match match)
    {
        var line = match.Result("$_");
        var before = match.Index > 0 ? line[match.Index - 1] : ' ';
        var after = match.Index + match.Length < line.Length ? line[match.Index + match.Length] : ' ';
        return before == '[' && after == ']' ? "code" : string.Empty;
    }

    private static string Slug(string heading)
    {
        var slug = new StringBuilder();
        foreach (var character in heading.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character) || character is '-' or '_')
            {
                slug.Append(character);
            }
            else if (character == ' ')
            {
                slug.Append('-');
            }
        }

        return slug.ToString();
    }

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)")]
    private static partial Regex LinkPattern();

    [GeneratedRegex("`[^`]*`")]
    private static partial Regex InlineCode();
}
