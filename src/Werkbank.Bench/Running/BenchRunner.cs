using System.Globalization;

using Spectre.Console;

using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Cli;
using Werkbank.Cli.Headless;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm.Anthropic;
using Werkbank.Core.Sessions;
using Werkbank.Permissions;
using Werkbank.Sandbox;

namespace Werkbank.Bench.Running;

/// <summary>
/// <c>bench run</c> (spec AK-9.2, AK-9.3, plan.md, section 8): per task and repetition a fresh copy with a git commit
/// of the start, the agent headless in mode <c>auto</c> without network and without refusal fallback, then grading in
/// a fresh sandbox. Results, diffs and transcripts go to <c>bench/results/&lt;run-id&gt;/</c>.
/// </summary>
public sealed class BenchRunner(BenchContext context, WerkbankSettings settings, string resultsDirectory, string workRoot)
{
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(60);

    /// <param name="budgetUsd">No new run starts once the runs so far cost this much.</param>
    /// <param name="label">Name of the variant at the end of the run ID; only lowercase letters, digits and hyphens.</param>
    public async Task<BenchRunInfo> RunAsync(BenchPlan plan, decimal? budgetUsd, CancellationToken cancellationToken, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (label is not null && !IsLabel(label))
        {
            throw new ArgumentException($"Ungültiges Label «{label}»: nur Kleinbuchstaben, Ziffern und Bindestriche.", nameof(label));
        }

        var started = context.Time.GetUtcNow();
        var info = new BenchRunInfo
        {
            RunId = $"{started.UtcDateTime:yyyyMMdd-HHmmss}-{plan.Suite}-{plan.Set}" + (label is null ? "" : "-" + label),
            Label = label,
            DisabledTools = [.. settings.DisabledTools.Order(StringComparer.Ordinal)],
            PromptCaching = settings.PromptCaching,
            Suite = plan.Suite,
            Set = plan.Set,
            Tasks = [.. plan.Tasks.Select(task => task.Id)],
            Repeats = plan.Repeats,
            Model = settings.Model,
            Effort = WerkbankConfiguration.Name(settings.Effort),
            Compaction = settings.Compaction.ToString().ToLowerInvariant(),
            CompactThresholdTokens = settings.CompactThresholdTokens,
            SdkVersion = AnthropicModelClient.SdkVersion,
            WerkbankCommit = GitHead.Read(Directory.GetCurrentDirectory()),
            BudgetUsd = budgetUsd,
            StartedAt = started,
        };
        var runDirectory = Path.Join(resultsDirectory, info.RunId);
        Directory.CreateDirectory(runDirectory);
        await File.WriteAllTextAsync(Path.Join(runDirectory, BenchResults.RunFile), BenchResults.ToJson(info), CancellationToken.None);

        var results = new List<TaskRunResult>();
        string? stopped = null;

        // Repetition by repetition, so a stop leaves every task with the same number of runs as far as possible.
        foreach (var repetition in Enumerable.Range(1, plan.Repeats))
        {
            foreach (var task in plan.Tasks)
            {
                var spent = results.Sum(result => result.CostUsd ?? 0m);
                if (budgetUsd is { } budget && spent >= budget)
                {
                    stopped = string.Create(CultureInfo.InvariantCulture, $"Budget von {budget:0.00} USD erreicht");
                    break;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    stopped = "Ctrl+C";
                    break;
                }

                var result = await RunOneAsync(task, repetition, runDirectory, cancellationToken);
                results.Add(result);
                await File.WriteAllTextAsync(
                    Path.Join(runDirectory, task.Id, repetition.ToString(CultureInfo.InvariantCulture), BenchResults.ResultFile),
                    BenchResults.ToJson(result),
                    CancellationToken.None);
                await context.Output.WriteLineAsync(Line(result));
            }

            if (stopped is not null)
            {
                break;
            }
        }

        if (stopped is null && cancellationToken.IsCancellationRequested)
        {
            stopped = "Ctrl+C";
        }

        info = info with
        {
            FinishedAt = context.Time.GetUtcNow(),
            Stopped = stopped,
            Runs = results.Count,
            Passed = results.Count(result => result.Passed),
            CostUsd = results.Sum(result => result.CostUsd ?? 0m),
        };
        await File.WriteAllTextAsync(Path.Join(runDirectory, BenchResults.RunFile), BenchResults.ToJson(info), CancellationToken.None);
        return info;
    }

    private async Task<TaskRunResult> RunOneAsync(BenchTask task, int repetition, string runDirectory, CancellationToken cancellationToken)
    {
        var resultDirectory = Path.Join(runDirectory, task.Id, repetition.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(resultDirectory);
        var work = Path.Join(workRoot, $"{task.Id}-{repetition}-{Guid.NewGuid():N}");
        var sessions = work + "-sessions";
        var result = new TaskRunResult
        {
            Task = task.Id,
            Repetition = repetition,
            Language = task.Meta.Language,
            Category = task.Meta.Category,
            Passed = false,
            Status = "error",
        };

        try
        {
            BenchWorkspace.Copy(task.Repo, work);
            if (await BenchWorkspace.CommitStartAsync(context, task.Meta.Image(), work, [], cancellationToken) is { } gitProblem)
            {
                return result with { Problem = gitProblem };
            }

            var request = new RunRequest(
                await File.ReadAllTextAsync(Path.Join(task.Directory, "task.md"), cancellationToken),
                work,
                PermissionMode.Auto,
                task.Meta.MaxTurns,
                task.Meta.MaxCostUsd);
            var run = await new RunCommand(BenchWorkspace.AgentContext(context, settings, sessions)).ExecuteAsync(request, cancellationToken);
            result = await RecordAsync(result, run, work, sessions, resultDirectory);
            if (cancellationToken.IsCancellationRequested)
            {
                return result with { Problem = "Abgebrochen (Ctrl+C), nicht bewertet." };
            }

            if (GradingPreparation.Prepare(task, work) is { } problem)
            {
                return result with { Problem = problem };
            }

            return Grade(result, task, await TestAsync(task, work, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return result with { Problem = "Abgebrochen (Ctrl+C), nicht bewertet." };
        }
        catch (SandboxException exception)
        {
            return result with { Problem = "Sandbox: " + exception.Message };
        }
        finally
        {
            BenchWorkspace.Delete(work);
            BenchWorkspace.Delete(sessions);
        }
    }

    private async Task<TestRun> TestAsync(BenchTask task, string work, CancellationToken cancellationToken)
    {
        var sandbox = await context.Sandboxes()(work, new SandboxOptions { Image = task.Meta.Image() }, cancellationToken);
        try
        {
            return await SandboxTaskTestRunner.RunTestsAsync(sandbox, work, task.Meta, cancellationToken);
        }
        finally
        {
            if (sandbox is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
        }
    }

    /// <summary>Spec AK-9.2: all hidden tests and all tests green at the start pass.</summary>
    internal static TaskRunResult Grade(TaskRunResult result, BenchTask task, TestRun tests)
    {
        if (tests.Problem is { } problem)
        {
            return result with { Problem = "Tests: " + problem };
        }

        var baseline = Baseline.FromJson(File.ReadAllText(task.Baseline))!;
        bool Passes(string test) => tests.Tests.TryGetValue(test, out var status) && status == TestStatus.Passed;
        var hiddenFailed = baseline.HiddenTests.Where(test => !Passes(test)).ToList();
        var visibleBroken = baseline.GreenAtStart.Where(test => !Passes(test)).ToList();
        return result with { Passed = hiddenFailed.Count == 0 && visibleBroken.Count == 0, HiddenFailed = hiddenFailed, VisibleBroken = visibleBroken };
    }

    /// <summary>Stores diff and transcript (with the workspace path hidden) and takes the metrics.</summary>
    private static async Task<TaskRunResult> RecordAsync(TaskRunResult result, RunResult run, string work, string sessions, string resultDirectory)
    {
        await File.WriteAllTextAsync(Path.Join(resultDirectory, "diff.patch"), run.Diff, CancellationToken.None);
        var counts = new TranscriptCounts(0, 0);
        if (run.SessionId is { } sessionId && File.Exists(new SessionStore(sessions).PathOf(sessionId)))
        {
            var transcript = await File.ReadAllTextAsync(new SessionStore(sessions).PathOf(sessionId), CancellationToken.None);
            counts = TranscriptCounts.Read(transcript);
            await File.WriteAllTextAsync(Path.Join(resultDirectory, "transcript.jsonl"), BenchResults.HidePath(transcript, work), CancellationToken.None);
        }

        var metrics = run.Metrics;
        return result with
        {
            Status = run.Status,
            Problem = run.Status == "error" ? "Agent: " + (run.Error ?? "Fehler") : null,
            SessionId = run.SessionId,
            Turns = metrics?.Turns ?? 0,
            ToolCalls = metrics?.ToolCalls ?? 0,
            ToolErrors = counts.ToolErrors,
            Approvals = counts.Approvals,
            InputTokens = metrics?.InputTokens ?? 0,
            OutputTokens = metrics?.OutputTokens ?? 0,
            CacheReadInputTokens = metrics?.CacheReadInputTokens ?? 0,
            CacheCreationInputTokens = metrics?.CacheCreationInputTokens ?? 0,
            CostUsd = metrics?.CostUsd,
            DurationMs = metrics?.DurationMs ?? 0,
            Compactions = metrics?.Compactions ?? 0,
            Refused = run.Refusal is not null,
            RefusalCategory = run.Refusal?.Category,
        };
    }

    internal static string Line(TaskRunResult result)
    {
        var outcome = result.Passed ? "bestanden" : "nicht bestanden";
        var reason = result.Problem ?? (result.Passed ? null : Reason(result));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{result.Task} #{result.Repetition}  {outcome}{(reason is null ? "" : $" ({reason})")}  {result.Turns} Turns  {Cost(result.CostUsd)}  {result.DurationMs / 1000.0:0} s");
    }

    private static string Reason(TaskRunResult result) =>
        result.HiddenFailed.Count > 0 ? $"{result.HiddenFailed.Count} versteckte Tests rot" :
        result.VisibleBroken.Count > 0 ? $"{result.VisibleBroken.Count} sichtbare Tests kaputt" : result.Status;

    /// <summary>A label for the run ID: 1 to 40 lowercase letters, digits and hyphens.</summary>
    internal static bool IsLabel(string label) =>
        label.Length is > 0 and <= 40 && label.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    internal static string Cost(decimal? usd) => usd is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value:0.00} USD") : "– USD";
}
