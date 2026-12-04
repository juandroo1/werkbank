namespace Werkbank.Tools.Files;

/// <summary>A change of a file by <c>edit_file</c> or <c>write_file</c>.</summary>
/// <param name="Path">Path relative to the workspace, with <c>/</c>.</param>
/// <param name="Created">The file did not exist before.</param>
/// <param name="Diff">The change as a unified diff, not cut.</param>
public sealed record FileChange(string Path, bool Created, string Diff);

/// <summary>Learns about every file change, for the diff in the terminal UI (spec AK-1.2, task 3.2).</summary>
public interface IFileChangeObserver
{
    void FileChanged(FileChange change);
}
