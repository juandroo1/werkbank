using System.Globalization;
using System.Text;
using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary><c>list_files</c> (spec AK-2.2): files matching a glob, sorted, without ignored files, at most 500.</summary>
/// <param name="guard">The guard of the workspace.</param>
/// <param name="hidden">Files a deny rule forbids (task 2.5); they are left out.</param>
public sealed class ListFilesTool(PathGuard guard, Func<string, bool>? hidden = null) : ITool
{
    public const int MaxResults = 500;

    private readonly WorkspaceWalker walker = new(guard, hidden);

    public ToolDefinition Definition { get; } = new(
        "list_files",
        ToolPrompts.Description("list_files"),
        ToolPrompts.Schema("""
            {
              "type": "object",
              "properties": {
                "pattern": { "type": "string" },
                "path": { "type": "string" }
              },
              "required": ["pattern"],
              "additionalProperties": false
            }
            """));

    public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var pattern = input.GetProperty("pattern").GetString()!;
        var path = input.TryGetProperty("path", out var pathValue) ? pathValue.GetString()! : ".";
        if (Directories.Open(guard, path) is not { } start)
        {
            return Task.FromResult(Directories.NotFound(path));
        }

        if (start.Error is { } error)
        {
            return Task.FromResult(error);
        }

        var glob = Glob.Parse(Directories.TrimPattern(pattern));
        var prefix = start.Path.RelativePath.Length == 0 ? 0 : start.Path.RelativePath.Length + 1;
        var output = new StringBuilder();
        var count = 0;
        foreach (var entry in walker.Walk(start.Path, cancellationToken))
        {
            if (!glob.IsMatch(entry.RelativePath[prefix..]))
            {
                continue;
            }

            if (++count <= MaxResults)
            {
                output.Append(entry.RelativePath).Append('\n');
            }
        }

        if (count == 0)
        {
            return Task.FromResult(ToolOutcome.Success($"No files match \"{pattern}\" in {Directories.Display(path)}."));
        }

        if (count > MaxResults)
        {
            output.Append(CultureInfo.InvariantCulture, $"[Showing the first {MaxResults} of {count} files. Use a narrower pattern or path.]");
        }

        return Task.FromResult(ToolOutcome.Success(output.ToString().TrimEnd('\n')));
    }
}

/// <summary>A start directory for <c>list_files</c> and <c>search</c>, or why there is none.</summary>
internal sealed record StartDirectory(WorkspacePath Path, ToolOutcome? Error = null);

internal static class Directories
{
    /// <summary>The checked directory, an error for the model, or null if it does not exist.</summary>
    public static StartDirectory? Open(PathGuard guard, string path)
    {
        WorkspacePath resolved;
        try
        {
            resolved = guard.Resolve(path, PathAccess.Read);
        }
        catch (PathGuardException exception)
        {
            return new StartDirectory(new WorkspacePath("", ""), ToolOutcome.Error(exception.Message));
        }

        return Directory.Exists(resolved.FullPath) ? new StartDirectory(resolved) : null;
    }

    public static ToolOutcome NotFound(string path) => ToolOutcome.Error($"Directory not found: \"{path}\".");

    /// <summary>A leading <c>./</c> or <c>/</c> means the start directory.</summary>
    public static string TrimPattern(string pattern) =>
        pattern.StartsWith("./", StringComparison.Ordinal) ? pattern[2..] : pattern.TrimStart('/');

    public static string Display(string path) => path is "." or "" ? "the workspace" : $"\"{path}\"";
}
