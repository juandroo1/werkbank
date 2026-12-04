using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>
/// <c>write_file</c> (spec AK-2.4): creates a file, or replaces an existing one after it was read in this session and
/// has not changed since. A replaced file keeps its line endings and encoding. The model gets a short summary; the
/// diff goes to the observer.
/// </summary>
public sealed class WriteFileTool(PathGuard guard, ReadTracker tracker, IFileChangeObserver? observer = null) : ITool
{
    private readonly WriteAccess access = new(guard, tracker, observer);

    public ToolDefinition Definition { get; } = new(
        "write_file",
        ToolPrompts.Description("write_file"),
        ToolPrompts.Schema("""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string" },
                "content": { "type": "string" }
              },
              "required": ["path", "content"],
              "additionalProperties": false
            }
            """),
        EagerInputStreaming: true);

    public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var path = input.GetProperty("path").GetString()!;
        var content = input.GetProperty("content").GetString()!;
        try
        {
            return Task.FromResult(Write(path, content));
        }
        catch (PathGuardException exception)
        {
            return Task.FromResult(ToolOutcome.Error(exception.Message));
        }
    }

    private ToolOutcome Write(string path, string content)
    {
        var resolved = access.Guard.Resolve(path, PathAccess.Write);
        if (!File.Exists(resolved.FullPath))
        {
            access.Write(path, null, content, TextEncoding.Utf8);
            return ToolOutcome.Success($"Created \"{path}\" ({WriteAccess.LineCount(content)} lines).");
        }

        var notRead = $"\"{path}\" already exists and has not been read in this session. Read it with read_file before replacing it, or use edit_file.";
        var (existing, error) = access.ReadChecked(path, resolved, "write_file", notRead, strict: false);
        if (error is not null)
        {
            return error;
        }

        var text = FileContent.WithLineEndings(content, existing!.UsesCrlf);
        access.Write(path, existing.Text, text, existing.Encoding);
        return ToolOutcome.Success($"Replaced the content of \"{path}\" ({WriteAccess.LineCount(text)} lines).");
    }
}
