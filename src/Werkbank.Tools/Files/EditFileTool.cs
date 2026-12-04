using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>
/// <c>edit_file</c> (spec AK-2.3): replaces an exact piece of text in a file that was read in this session (or written
/// by Werkbank) and has not changed since. Line endings and encoding stay as they are; the result is a unified diff.
/// </summary>
public sealed class EditFileTool(PathGuard guard, ReadTracker tracker, IFileChangeObserver? observer = null) : ITool
{
    private readonly WriteAccess access = new(guard, tracker, observer);

    public ToolDefinition Definition { get; } = new(
        "edit_file",
        ToolPrompts.Description("edit_file"),
        ToolPrompts.Schema("""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string" },
                "old_text": { "type": "string" },
                "new_text": { "type": "string" },
                "replace_all": { "type": "boolean" }
              },
              "required": ["path", "old_text", "new_text"],
              "additionalProperties": false
            }
            """),
        EagerInputStreaming: true);

    public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var path = input.GetProperty("path").GetString()!;
        var oldText = FileContent.WithLineEndings(input.GetProperty("old_text").GetString()!, crlf: false);
        var newText = FileContent.WithLineEndings(input.GetProperty("new_text").GetString()!, crlf: false);
        var replaceAll = input.TryGetProperty("replace_all", out var all) && all.GetBoolean();
        if (oldText.Length == 0)
        {
            return Task.FromResult(ToolOutcome.Error("old_text must not be empty. Use write_file to create a new file."));
        }

        if (oldText == newText)
        {
            return Task.FromResult(ToolOutcome.Error("old_text and new_text are identical; nothing to change."));
        }

        try
        {
            return Task.FromResult(Edit(path, oldText, newText, replaceAll));
        }
        catch (PathGuardException exception)
        {
            return Task.FromResult(ToolOutcome.Error(exception.Message));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult(ToolOutcome.Error(WriteAccess.NotFound(path)));
        }
    }

    private ToolOutcome Edit(string path, string oldText, string newText, bool replaceAll)
    {
        var resolved = access.Guard.Resolve(path, PathAccess.Write);
        if (!File.Exists(resolved.FullPath) && !Directory.Exists(resolved.FullPath))
        {
            return ToolOutcome.Error(WriteAccess.NotFound(path));
        }

        var notRead = $"\"{path}\" has not been read in this session. Read it with read_file before editing it.";
        var (content, error) = access.ReadChecked(path, resolved, "edit_file", notRead, strict: true);
        if (error is not null)
        {
            return error;
        }

        // The model writes LF. In a file with CRLF the CRLF form is tried first, then the LF form, so only the replaced
        // text changes and files with mixed line endings stay as they are elsewhere.
        var text = content!.Text;
        var (find, replace, count) = (oldText, newText, Count(text, oldText));
        if (text.Contains("\r\n", StringComparison.Ordinal))
        {
            var crlfOld = FileContent.WithLineEndings(oldText, crlf: true);
            var crlfCount = crlfOld == oldText ? 0 : Count(text, crlfOld);
            if (crlfCount > 0)
            {
                (find, replace, count) = (crlfOld, FileContent.WithLineEndings(newText, crlf: true), crlfCount);
            }
        }

        if (count == 0)
        {
            return ToolOutcome.Error(
                $"old_text was not found in \"{path}\". It must match the file exactly, including whitespace and indentation, without line numbers. Read the file again if unsure.");
        }

        if (count > 1 && !replaceAll)
        {
            return ToolOutcome.Error(
                $"old_text occurs {count} times in \"{path}\". Include more surrounding lines to make it unique, or set replace_all to true to replace every occurrence.");
        }

        var index = text.IndexOf(find, StringComparison.Ordinal);
        var changed = replaceAll ? text.Replace(find, replace, StringComparison.Ordinal) : string.Concat(text.AsSpan(0, index), replace, text.AsSpan(index + find.Length));
        var diff = access.Write(path, text, changed, content.Encoding);
        var occurrences = count == 1 ? "1 occurrence" : $"{count} occurrences";
        return ToolOutcome.Success($"Replaced {occurrences} in \"{path}\".\n{diff}");
    }

    /// <summary>Non-overlapping occurrences.</summary>
    private static int Count(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
