using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>An entry found while walking the workspace.</summary>
/// <param name="RelativePath">Path relative to the workspace, with <c>/</c>.</param>
/// <param name="IsLink">A link; listed, but never followed.</param>
public sealed record WalkEntry(string RelativePath, bool IsLink);

/// <summary>
/// Walks a directory of the workspace for <c>list_files</c> and <c>search</c>: entries sorted by name, <c>.git</c>
/// skipped, ignore files applied (also those in the directories above the start), links never followed, as ripgrep
/// does by default. Only names come from the walk; file contents, ignore files included, are read through the guard.
/// Files <paramref name="hidden"/> names (those a deny rule forbids, task 2.5) are left out.
/// </summary>
/// <param name="guard">The guard of the workspace.</param>
/// <param name="hidden">Workspace-relative paths of files to leave out; null for none.</param>
public sealed class WorkspaceWalker(PathGuard guard, Func<string, bool>? hidden = null)
{
    private const long MaxIgnoreFile = 1_000_000;

    private static readonly StringComparison NameComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Files and links below the directory <paramref name="start"/>, depth first.</summary>
    public IEnumerable<WalkEntry> Walk(WorkspacePath start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);

        var ignores = new List<GitIgnore>();
        Load(ignores, ".git/info/exclude", "");
        Load(ignores, ".gitignore", "");
        var parts = start.RelativePath.Length == 0 ? [] : start.RelativePath.Split('/');
        for (var depth = 1; depth < parts.Length; depth++)
        {
            var directory = string.Join('/', parts[..depth]);
            Load(ignores, $"{directory}/.gitignore", directory);
        }

        return Walk(start.FullPath, start.RelativePath, ignores, cancellationToken);
    }

    private IEnumerable<WalkEntry> Walk(string directory, string relative, List<GitIgnore> ignores, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var pushed = relative.Length > 0 && Load(ignores, $"{relative}/.gitignore", relative);
        try
        {
            var entries = new DirectoryInfo(directory).EnumerateFileSystemInfos().OrderBy(entry => entry.Name, StringComparer.Ordinal).ToList();
            foreach (var entry in entries)
            {
                if (entry.Name.Equals(".git", NameComparison))
                {
                    continue;
                }

                var path = relative.Length == 0 ? entry.Name : $"{relative}/{entry.Name}";
                var isLink = entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
                var isDirectory = !isLink && entry is DirectoryInfo;
                if (GitIgnore.IsIgnored(ignores, path, isDirectory) || (!isDirectory && hidden?.Invoke(path) == true))
                {
                    continue;
                }

                if (isDirectory)
                {
                    foreach (var child in Walk(entry.FullName, path, ignores, cancellationToken))
                    {
                        yield return child;
                    }
                }
                else
                {
                    yield return new WalkEntry(path, isLink);
                }
            }
        }
        finally
        {
            if (pushed)
            {
                ignores.RemoveAt(ignores.Count - 1);
            }
        }
    }

    /// <summary>Adds an ignore file if it exists and the guard lets it be read; otherwise nothing.</summary>
    private bool Load(List<GitIgnore> ignores, string relativePath, string baseDirectory)
    {
        if (!File.Exists(Path.Join(guard.Root, relativePath)))
        {
            return false;
        }

        try
        {
            using var file = guard.OpenRead(relativePath);
            if (file.Stream.Length > MaxIgnoreFile)
            {
                return false;
            }

            using var reader = new StreamReader(file.Stream);
            ignores.Add(GitIgnore.Parse(baseDirectory, reader.ReadToEnd()));
            return true;
        }
        catch (Exception exception) when (exception is PathGuardException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
