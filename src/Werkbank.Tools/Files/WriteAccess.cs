using System.Text;

using Werkbank.Core.Agent;
using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>What <c>edit_file</c> and <c>write_file</c> share: the check against the read tracker, writing, the diff.</summary>
internal sealed class WriteAccess(PathGuard guard, ReadTracker tracker, IFileChangeObserver? observer)
{
    public const int MaxDiff = 20_000;

    public PathGuard Guard => guard;

    /// <summary>
    /// The current content of an existing file, if it was read in this session and has not changed since; otherwise
    /// the error for the model.
    /// </summary>
    public (FileContent? Content, ToolOutcome? Error) ReadChecked(string path, WorkspacePath resolved, string tool, string notRead, bool strict)
    {
        // Opened first, so a directory or a refused path gets the guard's own message.
        using var file = guard.OpenRead(path);
        if (tracker.HashOf(resolved.RelativePath) is not { } recorded)
        {
            return (null, ToolOutcome.Error(notRead));
        }

        if (file.Stream.Length > FileContent.MaxSize)
        {
            return (null, ToolOutcome.Error($"\"{path}\" is larger than 10 MB; {tool} only changes smaller files."));
        }

        FileContent content;
        try
        {
            content = FileContent.Read(file, strict);
        }
        catch (DecoderFallbackException)
        {
            return (null, ToolOutcome.Error($"\"{path}\" is not valid UTF-8 text; it cannot be changed without damaging it."));
        }

        if (content.Sha256 != recorded)
        {
            return (null, ToolOutcome.Error(
                $"\"{path}\" has changed since it was last read (for example by run_command). Read it again before changing it."));
        }

        return (content, null);
    }

    /// <summary>Writes the text through the guard, records it as known and reports the change.</summary>
    /// <returns>The diff for the model, cut to <see cref="MaxDiff"/> characters.</returns>
    public string Write(string path, string? before, string after, TextEncoding encoding)
    {
        var bytes = FileContent.Encode(after, encoding);
        WorkspacePath written;
        using (var file = guard.OpenWrite(path))
        {
            file.Stream.Write(bytes);
            written = file.Path;
        }

        tracker.Record(written.RelativePath, FileContent.Hash(bytes));
        var diff = UnifiedDiff.Create(written.RelativePath, before, after);
        observer?.FileChanged(new FileChange(written.RelativePath, before is null, diff));
        return diff.Length <= MaxDiff ? diff.TrimEnd('\n') : $"{diff[..MaxDiff]}\n[Diff cut at {MaxDiff} characters.]";
    }

    public static string NotFound(string path) => $"File not found: \"{path}\". Use write_file to create a new file.";

    /// <summary>Number of lines as a line-based tool counts them.</summary>
    public static int LineCount(string text) =>
        text.Length == 0 ? 0 : text.Count(character => character == '\n') + (text[^1] == '\n' ? 0 : 1);
}
