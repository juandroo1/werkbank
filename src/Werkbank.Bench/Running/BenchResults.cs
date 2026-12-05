using System.Text.Json;
using System.Text.Json.Serialization;

namespace Werkbank.Bench.Running;

/// <summary><c>run.json</c>: what was measured with which configuration (spec AK-9.4).</summary>
public sealed record BenchRunInfo
{
    public required string RunId { get; init; }

    public required string Suite { get; init; }

    public required string Set { get; init; }

    public required IReadOnlyList<string> Tasks { get; init; }

    public required int Repeats { get; init; }

    public required string Model { get; init; }

    public required string Effort { get; init; }

    public required string Compaction { get; init; }

    public required int CompactThresholdTokens { get; init; }

    /// <summary>Name of the variant, also at the end of the run ID, e.g. <c>whole-file</c>; null for none.</summary>
    public string? Label { get; init; }

    /// <summary>Tools the ablation left out (plan.md, section 8).</summary>
    public IReadOnlyList<string> DisabledTools { get; init; } = [];

    /// <summary>Cache breakpoints were set; missing in older runs: true.</summary>
    public bool PromptCaching { get; init; } = true;

    public required string SdkVersion { get; init; }

    public string? WerkbankCommit { get; init; }

    public decimal? BudgetUsd { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>Why the run stopped early: budget or Ctrl+C; null if every planned run ran.</summary>
    public string? Stopped { get; init; }

    public int Runs { get; init; }

    public int Passed { get; init; }

    public decimal CostUsd { get; init; }

    /// <summary>Runs with the same configuration can be compared.</summary>
    public bool SameConfiguration(BenchRunInfo other) =>
        other.Suite == Suite && other.Set == Set && other.Model == Model && other.Effort == Effort
        && other.Compaction == Compaction && other.CompactThresholdTokens == CompactThresholdTokens
        && other.DisabledTools.SequenceEqual(DisabledTools, StringComparer.Ordinal) && other.PromptCaching == PromptCaching;
}

/// <summary><c>result.json</c>: one task in one repetition (spec AK-9.3).</summary>
public sealed record TaskRunResult
{
    public required string Task { get; init; }

    public required int Repetition { get; init; }

    public required string Language { get; init; }

    public required string Category { get; init; }

    public required bool Passed { get; init; }

    /// <summary>Status of the agent run, as in <c>werkbank run --json</c>.</summary>
    public required string Status { get; init; }

    /// <summary>Why the run could not be graded or failed outside the tests, for example tampering.</summary>
    public string? Problem { get; init; }

    public IReadOnlyList<string> HiddenFailed { get; init; } = [];

    public IReadOnlyList<string> VisibleBroken { get; init; } = [];

    public string? SessionId { get; init; }

    public int Turns { get; init; }

    public int ToolCalls { get; init; }

    public int ToolErrors { get; init; }

    /// <summary>Tool calls that would have needed a person; headless they were denied.</summary>
    public int Approvals { get; init; }

    public long InputTokens { get; init; }

    public long OutputTokens { get; init; }

    public long CacheReadInputTokens { get; init; }

    public long CacheCreationInputTokens { get; init; }

    public decimal? CostUsd { get; init; }

    /// <summary>Duration of the agent run, without the grading.</summary>
    public long DurationMs { get; init; }

    public int Compactions { get; init; }

    public bool Refused { get; init; }

    public string? RefusalCategory { get; init; }
}

/// <summary>Reads and writes the results under <c>bench/results/</c>.</summary>
public static class BenchResults
{
    public const string RunFile = "run.json";

    public const string ResultFile = "result.json";

    /// <summary>Replaces the local path of a workspace in transcripts (plan.md, decision log: public repository).</summary>
    public const string WorkspacePlaceholder = "<workspace>";

    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Options).ReplaceLineEndings("\n") + "\n";

    /// <summary>
    /// Replaces the workspace path as it appears in JSON: with escaped backslashes, with single backslashes and with
    /// forward slashes.
    /// </summary>
    /// <param name="placeholder">What the path is replaced with; by default <c>&lt;workspace&gt;</c>.</param>
    public static string HidePath(string text, string workspace, string placeholder = WorkspacePlaceholder)
    {
        ArgumentNullException.ThrowIfNull(text);
        var full = Path.GetFullPath(workspace).TrimEnd('\\', '/');
        foreach (var variant in new[] { full.Replace("\\", "\\\\", StringComparison.Ordinal), full, full.Replace('\\', '/') }.Distinct())
        {
            text = text.Replace(variant, placeholder, StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }

    /// <summary>Earlier runs in <paramref name="resultsDirectory"/>, oldest first; unreadable ones are skipped.</summary>
    public static IReadOnlyList<(BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)> Load(string resultsDirectory)
    {
        if (!Directory.Exists(resultsDirectory))
        {
            return [];
        }

        var runs = new List<(BenchRunInfo, IReadOnlyList<TaskRunResult>)>();
        foreach (var directory in Directory.EnumerateDirectories(resultsDirectory).Order(StringComparer.Ordinal))
        {
            try
            {
                var info = JsonSerializer.Deserialize<BenchRunInfo>(File.ReadAllText(Path.Join(directory, RunFile)), Options);
                if (info is null)
                {
                    continue;
                }

                var results = Directory.EnumerateFiles(directory, ResultFile, SearchOption.AllDirectories)
                    .Order(StringComparer.Ordinal)
                    .Select(file => JsonSerializer.Deserialize<TaskRunResult>(File.ReadAllText(file), Options))
                    .OfType<TaskRunResult>()
                    .ToList();
                runs.Add((info, results));
            }
            catch (Exception exception) when (exception is IOException or JsonException)
            {
                // A run without run.json or with a broken file does not count.
            }
        }

        return runs;
    }
}
