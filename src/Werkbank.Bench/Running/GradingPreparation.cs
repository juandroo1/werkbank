using Werkbank.Bench.Tasks;
using Werkbank.Tools.Files;
using Werkbank.Tools.Paths;

namespace Werkbank.Bench.Running;

/// <summary>
/// Prepares the workspace of the agent for grading (spec AK-9.2): protected files get their original content back,
/// files the agent added that match a protected pattern are removed, the hidden tests are copied in. Runs only after
/// the container of the agent is gone, so nothing changes the workspace meanwhile (plan.md, decision log). Every write
/// goes through the PathGuard; a link where a protected or hidden file or one of its directories belongs counts as
/// tampering.
/// </summary>
public static class GradingPreparation
{
    private static readonly string[] Skipped = [".git", ".werkbank"];

    /// <returns>Null if the workspace is ready, otherwise why the run fails.</returns>
    public static string? Prepare(BenchTask task, string workspace)
    {
        ArgumentNullException.ThrowIfNull(task);

        var globs = task.Meta.Protected.Select(Glob.Parse).ToList();
        var originals = BenchTask.Files(task.Repo).Where(file => globs.Any(glob => glob.IsMatch(file))).ToList();
        var hidden = BenchTask.Files(task.HiddenTests);
        var placed = originals.Concat(hidden).ToList();

        var guard = new PathGuard(workspace);
        var root = guard.Root;
        var added = new List<string>();
        var problem = Walk(root, "", globs, originals, placed, added);
        if (problem is not null)
        {
            return problem;
        }

        foreach (var file in added)
        {
            // The walk saw only real directories on the way, and no process runs in the workspace any more.
            File.Delete(Path.Join(root, file));
        }

        foreach (var (file, source) in originals.Select(file => (file, Path.Join(task.Repo, file)))
            .Concat(hidden.Select(file => (file, Path.Join(task.HiddenTests, file)))))
        {
            try
            {
                var expected = Path.GetFullPath(Path.Join(root, file));
                using var target = guard.OpenWrite(file);
                if (!string.Equals(target.Path.FullPath, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return $"Manipulation: {file} führt über einen Link nach {target.Path.RelativePath}.";
                }

                using var content = File.OpenRead(source);
                content.CopyTo(target.Stream);
            }
            catch (Exception exception) when (exception is PathGuardException or IOException or UnauthorizedAccessException)
            {
                return $"Manipulation: {file} lässt sich nicht zurücksetzen ({exception.Message})";
            }
        }

        return null;
    }

    /// <summary>Walks the workspace without following links; collects added protected files.</summary>
    private static string? Walk(string root, string relative, List<Glob> globs, List<string> originals, List<string> placed, List<string> added)
    {
        foreach (var entry in new DirectoryInfo(Path.Join(root, relative)).EnumerateFileSystemInfos())
        {
            var path = relative.Length == 0 ? entry.Name : $"{relative}/{entry.Name}";
            if (relative.Length == 0 && Skipped.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var protectedPath = globs.Any(glob => glob.IsMatch(path));
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                if (protectedPath || placed.Any(file => file.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)))
                {
                    return $"Manipulation: {path} ist ein Link.";
                }

                continue;
            }

            if (entry is DirectoryInfo)
            {
                if (Walk(root, path, globs, originals, placed, added) is { } problem)
                {
                    return problem;
                }
            }
            else if (protectedPath && !originals.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                added.Add(path);
            }
        }

        return null;
    }
}
