using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>
/// <c>search</c> (spec AK-2.2): a regular expression over the files of the workspace, matches as <c>file:line: text</c>,
/// at most 200. The regex runs with the non-backtracking engine, so its run time is linear in the input and a regex
/// from the model cannot hang the session (ReDoS). Every file is opened through the guard.
/// </summary>
/// <param name="guard">The guard of the workspace.</param>
/// <param name="hidden">Files a deny rule forbids (task 2.5); they are not read.</param>
public sealed class SearchTool(PathGuard guard, Func<string, bool>? hidden = null) : ITool
{
    public const int MaxMatches = 200;
    public const int MaxLineLength = 500;
    public const long MaxFileSize = 10 * 1024 * 1024;

    private readonly WorkspaceWalker walker = new(guard, hidden);

    public ToolDefinition Definition { get; } = new(
        "search",
        ToolPrompts.Description("search"),
        ToolPrompts.Schema("""
            {
              "type": "object",
              "properties": {
                "regex": { "type": "string" },
                "path": { "type": "string" },
                "glob": { "type": "string" }
              },
              "required": ["regex"],
              "additionalProperties": false
            }
            """));

    public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var pattern = input.GetProperty("regex").GetString()!;
        var path = input.TryGetProperty("path", out var pathValue) ? pathValue.GetString()! : ".";
        var glob = input.TryGetProperty("glob", out var globValue) ? Glob.Parse(Directories.TrimPattern(globValue.GetString()!)) : null;

        Regex regex;
        try
        {
            regex = new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return Task.FromResult(ToolOutcome.Error($"Invalid regex: {exception.Message}"));
        }

        IEnumerable<string> files;
        if (Directories.Open(guard, path) is { } start)
        {
            if (start.Error is { } error)
            {
                return Task.FromResult(error);
            }

            var prefix = start.Path.RelativePath.Length == 0 ? 0 : start.Path.RelativePath.Length + 1;
            files = walker.Walk(start.Path, cancellationToken)
                .Where(entry => !entry.IsLink && (glob is null || glob.IsMatch(entry.RelativePath[prefix..])))
                .Select(entry => entry.RelativePath);
        }
        else if (File.Exists(guard.Resolve(path, PathAccess.Read).FullPath))
        {
            files = [path];
        }
        else
        {
            return Task.FromResult(Directories.NotFound(path));
        }

        var output = new StringBuilder();
        var matches = 0;
        var skippedLarge = 0;
        var more = false;
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (SearchFile(file, regex, output, ref matches, cancellationToken))
            {
                case FileResult.TooLarge:
                    skippedLarge++;
                    break;
                case FileResult.LimitReached:
                    more = true;
                    break;
            }

            if (more)
            {
                break;
            }
        }

        if (matches == 0 && skippedLarge == 0)
        {
            return Task.FromResult(ToolOutcome.Success($"No matches for /{pattern}/ in {Directories.Display(path)}."));
        }

        if (matches == 0)
        {
            output.Append(CultureInfo.InvariantCulture, $"No matches for /{pattern}/ in {Directories.Display(path)}.\n");
        }

        if (more)
        {
            output.Append(CultureInfo.InvariantCulture, $"[Showing the first {MaxMatches} matches; there are more. Use a narrower regex, path or glob.]\n");
        }

        if (skippedLarge > 0)
        {
            output.Append(CultureInfo.InvariantCulture, $"[Skipped {skippedLarge} files over 10 MB.]\n");
        }

        return Task.FromResult(ToolOutcome.Success(output.ToString().TrimEnd('\n')));
    }

    private FileResult SearchFile(string path, Regex regex, StringBuilder output, ref int matches, CancellationToken cancellationToken)
    {
        GuardedFile file;
        try
        {
            file = guard.OpenRead(path);
        }
        catch (Exception exception) when (exception is PathGuardException or IOException or UnauthorizedAccessException)
        {
            // Changed or refused since the walk; a search skips what it cannot read, as ripgrep does.
            return FileResult.Searched;
        }

        using (file)
        {
            if (file.Stream.Length > MaxFileSize)
            {
                return FileResult.TooLarge;
            }

            if (TextFiles.IsBinary(file.Stream))
            {
                return FileResult.Searched;
            }

            using var reader = new StreamReader(file.Stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var number = 0;
            while (reader.ReadLine() is { } line)
            {
                number++;
                if (number % 10_000 == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (!regex.IsMatch(line))
                {
                    continue;
                }

                if (matches == MaxMatches)
                {
                    return FileResult.LimitReached;
                }

                matches++;
                output.Append(CultureInfo.InvariantCulture, $"{file.Path.RelativePath}:{number}: {TextFiles.Cut(line, MaxLineLength)}\n");
            }
        }

        return FileResult.Searched;
    }

    private enum FileResult
    {
        Searched,
        TooLarge,
        LimitReached,
    }
}
