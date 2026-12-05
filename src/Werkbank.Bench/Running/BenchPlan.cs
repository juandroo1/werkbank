using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;

namespace Werkbank.Bench.Running;

/// <summary>What <c>bench run</c> will run: tasks with their baselines, in how many repetitions.</summary>
public sealed record BenchPlan(string Suite, string Set, IReadOnlyList<BenchTask> Tasks, int Repeats)
{
    public const string Smoke = "smoke";

    public const string Full = "full";

    public const string BackendRefused = "Der Bench misst nur mit WERKBANK_LLM_BACKEND=api (spec AK-9.6).";

    public const string TestSetFile = "test-set.sha256";

    public int Runs => Tasks.Count * Repeats;

    /// <summary>The highest possible cost: every run uses its whole budget.</summary>
    public decimal UpperBoundUsd => Tasks.Sum(task => task.Meta.MaxCostUsd) * Repeats;

    /// <summary>Spec AK-9.6: only the API measures; the replay model is for the security suite.</summary>
    public static IReadOnlyList<string> CheckBackend(WerkbankSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Backend != LlmBackend.Api)
        {
            return [$"{BackendRefused} Eingestellt ist {WerkbankConfiguration.Name(settings.Backend)}."];
        }

        return settings.HasApiKey ? [] : ["ANTHROPIC_API_KEY fehlt; der Bench braucht ihn für Backend api."];
    }

    /// <summary>
    /// Selects the tasks of a suite and checks that each has a current baseline and, for the test set, that the set
    /// is frozen and unchanged (plan.md, section 8).
    /// </summary>
    /// <param name="tasksDirectory"><c>bench/tasks</c>; suites and the test set hash are next to it.</param>
    public static BenchPlan? Create(string tasksDirectory, string suite, string set, string? only, int? repeats, int defaultRepeats, List<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var benchDirectory = Path.GetDirectoryName(Path.GetFullPath(tasksDirectory)) ?? tasksDirectory;
        var directories = BenchTask.Find(tasksDirectory, set);

        if (suite == Smoke)
        {
            var listFile = Path.Join(benchDirectory, "suites", "smoke.txt");
            if (!File.Exists(listFile))
            {
                errors.Add($"Die Suite smoke fehlt: {listFile}.");
                return null;
            }

            var ids = File.ReadAllLines(listFile).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();
            var missing = ids.Where(id => !directories.Any(directory => Path.GetFileName(directory) == id)).ToList();
            errors.AddRange(missing.Select(id => $"Die Suite smoke nennt {id}, das gibt es in {set} nicht."));
            directories = [.. directories.Where(directory => ids.Contains(Path.GetFileName(directory)))];
        }

        if (only is not null)
        {
            directories = [.. directories.Where(directory => Path.GetFileName(directory) == only)];
            if (directories.Count == 0)
            {
                errors.Add($"Aufgabe {only} gehört nicht zur Suite {suite} in {set}.");
            }
        }
        else if (directories.Count == 0 && errors.Count == 0)
        {
            errors.Add($"Keine Aufgaben in {Path.Join(tasksDirectory, set)}.");
        }

        if (set == "test")
        {
            CheckTestSet(Path.Join(tasksDirectory, set), Path.Join(benchDirectory, TestSetFile), errors);
        }

        var tasks = new List<BenchTask>();
        foreach (var directory in directories)
        {
            var taskErrors = new List<string>();
            var task = BenchTask.Load(directory, set, taskErrors);
            errors.AddRange(taskErrors.Select(error => $"{Path.GetFileName(directory)}: {error}"));
            if (task is null)
            {
                continue;
            }

            if (CheckBaseline(task) is { } problem)
            {
                errors.Add($"{task.Id}: {problem} Zuerst: bench validate --set {set} --task {task.Id}");
                continue;
            }

            tasks.Add(task);
        }

        return errors.Count == 0 ? new BenchPlan(suite, set, tasks, repeats ?? (suite == Smoke ? 1 : defaultRepeats)) : null;
    }

    /// <returns>Null if the baseline belongs to this task and image.</returns>
    public static string? CheckBaseline(BenchTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (!File.Exists(task.Baseline))
        {
            return "baseline.json fehlt.";
        }

        Baseline? baseline;
        try
        {
            baseline = Baseline.FromJson(File.ReadAllText(task.Baseline));
        }
        catch (System.Text.Json.JsonException)
        {
            baseline = null;
        }

        if (baseline is null)
        {
            return "baseline.json ist ungültig.";
        }

        if (baseline.TaskHash != task.Hash())
        {
            return "baseline.json ist veraltet: die Aufgabe hat sich seit der Validierung geändert.";
        }

        return baseline.Image != task.Meta.Image() ? $"baseline.json wurde mit {baseline.Image} validiert, jetzt gilt {task.Meta.Image()}." : null;
    }

    /// <summary>
    /// <c>bench freeze</c> (task 4.5): writes the hash of the test set to <c>bench/test-set.sha256</c>. Every task of
    /// the set needs a current baseline. An existing, different hash is only replaced with <paramref name="force"/>;
    /// the change then shows in the Git history.
    /// </summary>
    /// <returns>The hash and whether the file changed, or null with <paramref name="errors"/>.</returns>
    public static (string Hash, bool Changed)? Freeze(string tasksDirectory, bool force, List<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        const string set = "test";
        var benchDirectory = Path.GetDirectoryName(Path.GetFullPath(tasksDirectory)) ?? tasksDirectory;
        var setDirectory = Path.Join(tasksDirectory, set);
        var directories = BenchTask.Find(tasksDirectory, set);
        if (directories.Count == 0)
        {
            errors.Add($"Keine Aufgaben in {setDirectory}.");
            return null;
        }

        foreach (var directory in directories)
        {
            var taskErrors = new List<string>();
            var task = BenchTask.Load(directory, set, taskErrors);
            errors.AddRange(taskErrors.Select(error => $"{Path.GetFileName(directory)}: {error}"));
            if (task is not null && CheckBaseline(task) is { } problem)
            {
                errors.Add($"{task.Id}: {problem} Zuerst: bench validate --set {set} --task {task.Id}");
            }
        }

        if (errors.Count > 0)
        {
            return null;
        }

        var hash = SetHash(setDirectory);
        var hashFile = Path.Join(benchDirectory, TestSetFile);
        if (File.Exists(hashFile))
        {
            if (File.ReadAllText(hashFile).Trim() == hash)
            {
                return (hash, false);
            }

            if (!force)
            {
                errors.Add($"Das Test-Set ist schon mit einem anderen Stand eingefroren ({TestSetFile}). Überschreiben nur mit --force; danach sind frühere Messungen auf test nicht mehr vergleichbar.");
                return null;
            }
        }

        File.WriteAllText(hashFile, hash + "\n");
        return (hash, true);
    }

    /// <summary>
    /// SHA-256 over every file of a set except the baselines, path and content: the frozen test set (task 4.5) is
    /// written to <c>bench/test-set.sha256</c>.
    /// </summary>
    public static string SetHash(string setDirectory)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in BenchTask.Files(setDirectory).Where(file => Path.GetFileName(file) != BenchTask.BaselineFile))
        {
            var content = File.ReadAllBytes(Path.Join(setDirectory, file));
            hash.AppendData(Encoding.UTF8.GetBytes($"{file}\n{content.Length.ToString(CultureInfo.InvariantCulture)}\n"));
            hash.AppendData(content);
        }

        return "sha256:" + Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static void CheckTestSet(string setDirectory, string hashFile, List<string> errors)
    {
        if (!File.Exists(hashFile))
        {
            errors.Add($"Das Test-Set ist noch nicht eingefroren ({TestSetFile} fehlt).");
            return;
        }

        if (File.ReadAllText(hashFile).Trim() != SetHash(setDirectory))
        {
            errors.Add($"Das Test-Set hat sich seit dem Einfrieren geändert ({TestSetFile} passt nicht).");
        }
    }
}
