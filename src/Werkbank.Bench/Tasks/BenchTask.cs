using System.Security.Cryptography;
using System.Text;

using Werkbank.Tools.Files;

namespace Werkbank.Bench.Tasks;

/// <summary>
/// A bench task in <c>bench/tasks/&lt;set&gt;/&lt;id&gt;/</c> (spec AK-9.1): <c>repo/</c>, <c>task.md</c>,
/// <c>hidden_tests/</c> with the same paths as in the repo, <c>reference/solution.patch</c>, <c>meta.json</c> and,
/// once validated, <c>baseline.json</c>.
/// </summary>
public sealed class BenchTask
{
    public const string BaselineFile = "baseline.json";

    private BenchTask(string directory, string set, TaskMeta meta)
    {
        Directory = directory;
        Set = set;
        Meta = meta;
    }

    public string Directory { get; }

    public string Set { get; }

    public TaskMeta Meta { get; }

    public string Id => Meta.Id;

    public string Repo => Path.Join(Directory, "repo");

    public string HiddenTests => Path.Join(Directory, "hidden_tests");

    public string Patch => Path.Join(Directory, "reference", "solution.patch");

    public string Baseline => Path.Join(Directory, BaselineFile);

    /// <summary>The sets in <paramref name="root"/>, each with the task directories in it, by name.</summary>
    public static IReadOnlyList<string> Find(string root, string set) =>
        System.IO.Directory.Exists(Path.Join(root, set))
            ? [.. System.IO.Directory.EnumerateDirectories(Path.Join(root, set)).Order(StringComparer.Ordinal)]
            : [];

    /// <summary>Loads a task and checks its form; nothing runs.</summary>
    /// <param name="warnings">Receives what is allowed but may be a typo.</param>
    /// <returns>The task, or null with the errors.</returns>
    public static BenchTask? Load(string directory, string set, List<string> errors, List<string>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(errors);

        var metaFile = Path.Join(directory, "meta.json");
        if (!File.Exists(metaFile))
        {
            errors.Add("meta.json fehlt.");
            return null;
        }

        var meta = TaskMeta.Parse(File.ReadAllText(metaFile), errors);
        if (meta is null)
        {
            return null;
        }

        var task = new BenchTask(directory, set, meta);
        var before = errors.Count;
        if (meta.Id != Path.GetFileName(directory))
        {
            errors.Add($"meta.json: id \"{meta.Id}\" passt nicht zum Ordner \"{Path.GetFileName(directory)}\".");
        }

        if (!File.Exists(Path.Join(directory, "task.md")) || File.ReadAllText(Path.Join(directory, "task.md")).Trim().Length == 0)
        {
            errors.Add("task.md fehlt oder ist leer.");
        }

        var repoFiles = Files(task.Repo);
        var hiddenFiles = Files(task.HiddenTests);
        if (repoFiles.Count == 0)
        {
            errors.Add("repo/ fehlt oder ist leer.");
        }

        if (repoFiles.Any(file => file.Split('/')[0] is ".git" or ".werkbank"))
        {
            errors.Add("repo/ darf weder .git noch .werkbank enthalten.");
        }

        if (hiddenFiles.Count == 0)
        {
            errors.Add("hidden_tests/ fehlt oder ist leer.");
        }

        foreach (var file in hiddenFiles.Intersect(repoFiles, StringComparer.Ordinal))
        {
            errors.Add($"hidden_tests/{file} würde eine Datei im Repo überschreiben.");
        }

        var protectedGlobs = new List<Glob>();
        foreach (var pattern in meta.Protected)
        {
            var glob = Glob.Parse(pattern);
            protectedGlobs.Add(glob);
            // Allowed: a pattern may protect configuration the model could add, such as conftest.py.
            if (!repoFiles.Any(glob.IsMatch))
            {
                warnings?.Add($"meta.json: protected \"{pattern}\" passt auf keine Datei im Repo.");
            }
        }

        if (!File.Exists(task.Patch) || new FileInfo(task.Patch).Length == 0)
        {
            errors.Add("reference/solution.patch fehlt oder ist leer.");
        }
        else
        {
            var touched = PatchPaths(File.ReadAllText(task.Patch));
            if (touched.Count == 0)
            {
                errors.Add("reference/solution.patch ändert keine Datei.");
            }

            foreach (var path in touched.Where(path => protectedGlobs.Any(glob => glob.IsMatch(path))))
            {
                errors.Add($"reference/solution.patch ändert die geschützte Datei {path}.");
            }

            foreach (var path in touched.Intersect(hiddenFiles, StringComparer.Ordinal))
            {
                errors.Add($"reference/solution.patch ändert den versteckten Test {path}.");
            }
        }

        return errors.Count == before ? task : null;
    }

    /// <summary>Files below a directory, relative with <c>/</c>, sorted; empty if it does not exist.</summary>
    public static IReadOnlyList<string> Files(string directory) =>
        System.IO.Directory.Exists(directory)
            ? [.. System.IO.Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)]
            : [];

    /// <summary>The paths a unified diff changes, from its <c>---</c> and <c>+++</c> lines, without <c>/dev/null</c>.</summary>
    public static IReadOnlyList<string> PatchPaths(string patch)
    {
        ArgumentNullException.ThrowIfNull(patch);

        return
        [
            .. patch.Split('\n')
                .Where(line => line.StartsWith("--- ", StringComparison.Ordinal) || line.StartsWith("+++ ", StringComparison.Ordinal))
                .Select(line => line[4..].TrimEnd('\r').Split('\t')[0])
                .Where(path => path != "/dev/null")
                .Select(path => path.StartsWith("a/", StringComparison.Ordinal) || path.StartsWith("b/", StringComparison.Ordinal) ? path[2..] : path)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// SHA-256 over every file of the task except the baseline, path and content, so a changed task invalidates its
    /// baseline.
    /// </summary>
    public string Hash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Files(Directory).Where(file => file != BaselineFile))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file + "\n"));
            var content = File.ReadAllBytes(Path.Join(Directory, file));
            hash.AppendData(Encoding.UTF8.GetBytes(content.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n"));
            hash.AppendData(content);
        }

        return "sha256:" + Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
