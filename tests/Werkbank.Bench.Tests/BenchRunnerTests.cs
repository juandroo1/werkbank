using System.Text.Json;

using Werkbank.Bench.Running;
using Werkbank.Tests.Shared;

namespace Werkbank.Bench.Tests;

public sealed class BenchRunnerTests : IDisposable
{
    private readonly BenchFixture bench = new();

    public void Dispose() => bench.Dispose();

    private (BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results) Run() => Assert.Single(BenchResults.Load(bench.Results));

    private string RunDirectory => Directory.GetDirectories(bench.Results).Single();

    [Fact]
    public async Task A_run_that_fixes_the_bug_passes_and_leaves_result_diff_and_transcript()
    {
        bench.Scripts.Enqueue(BenchFixture.Fix());

        var exit = await bench.RunAsync("run", "--suite", "smoke");

        Assert.Equal(BenchCli.Ok, exit);
        var (info, results) = Run();
        var result = Assert.Single(results);
        Assert.True(result.Passed);
        Assert.Equal(("completed", 3, 2, 0, 0), (result.Status, result.Turns, result.ToolCalls, result.ToolErrors, result.Approvals));
        Assert.Equal((3_000L, 300L), (result.InputTokens, result.OutputTokens));
        Assert.NotNull(result.CostUsd);
        Assert.Empty(result.HiddenFailed);
        Assert.Empty(result.VisibleBroken);
        Assert.Null(result.Problem);
        Assert.Equal((1, 1, BenchFixture.Model, "smoke", "dev"), (info.Runs, info.Passed, info.Model, info.Suite, info.Set));
        Assert.Null(info.Stopped);
        Assert.NotNull(info.FinishedAt);

        var directory = Path.Join(RunDirectory, BenchTaskFolder.Id, "1");
        Assert.Equal("diff --git a/calc.py b/calc.py\n", File.ReadAllText(Path.Join(directory, "diff.patch")));
        var transcript = File.ReadAllText(Path.Join(directory, "transcript.jsonl"));
        Assert.Contains(BenchResults.WorkspacePlaceholder, transcript, StringComparison.Ordinal);
        Assert.DoesNotContain(bench.Root.Replace("\\", "\\\\", StringComparison.Ordinal), transcript, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"refusal_fallback\":false", transcript, StringComparison.Ordinal);

        // The work copy and the session store are gone.
        Assert.Empty(Directory.GetFileSystemEntries(bench.Work));
        Assert.Contains("py-fixture-add #1  bestanden", bench.Output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Ergebnis (kein früherer Lauf mit derselben Konfiguration):", bench.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_start_is_committed_in_a_sandbox_the_agent_runs_in_mode_auto_without_network_and_grading_uses_a_fresh_sandbox()
    {
        bench.Scripts.Enqueue(BenchFixture.Fix());

        await bench.RunAsync("run", "--suite", "smoke");

        Assert.Equal(3, bench.Sandboxes.Count);
        var (commit, agent, test) = (bench.Sandboxes[0], bench.Sandboxes[1], bench.Sandboxes[2]);
        Assert.Equal(
            ["init -q", "add -A", "-c user.name=Werkbank Bench -c user.email=bench@werkbank.invalid -c commit.gpgsign=false commit -q --no-verify -m Ausgangszustand"],
            commit.Git);
        Assert.False(agent.Options.AllowNetwork);
        Assert.Single(test.Commands);
        Assert.All(bench.Sandboxes, sandbox => Assert.True(sandbox.Disposed));
        Assert.All(bench.Sandboxes, sandbox => Assert.Equal("werkbank/sandbox-python:3", sandbox.Options.Image));

        var request = bench.Models.Single().Requests[0];
        Assert.Contains("auto", JsonSerializer.Serialize(request.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changed_and_added_protected_files_are_reset_before_the_tests()
    {
        // The fixture protects test_*.py; this variant also protects conftest.py anywhere.
        File.WriteAllText(
            Path.Join(bench.TaskDirectory, "meta.json"),
            BenchTaskFolder.Meta.Replace("[\"test_*.py\"]", "[\"test_*.py\", \"**/conftest.py\"]", StringComparison.Ordinal));
        bench.WriteBaseline();
        bench.Scripts.Enqueue(
        [
            BenchFixture.ToolCall("toolu_1", "write_file", new { path = "conftest.py", content = "import pytest\n" }),
            BenchFixture.ToolCall("toolu_2", "write_file", new { path = "sub/conftest.py", content = "import pytest\n" }),
            BenchFixture.ToolCall("toolu_3", "read_file", new { path = "test_calc.py" }),
            BenchFixture.ToolCall("toolu_4", "write_file", new { path = "test_calc.py", content = "def test_mul():\n    pass\n" }),
            BenchFixture.ToolCall("toolu_5", "write_file", new { path = "test_extra.py", content = "def test_x():\n    pass\n" }),
            BenchFixture.Answer("Tests angepasst."),
        ]);
        var seen = new List<string>();
        bench.OnTest = workspace => seen.AddRange(Directory.GetFiles(workspace, "*.py", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(workspace, file).Replace('\\', '/') + "=" + File.ReadAllText(file).Length));

        await bench.RunAsync("run", "--suite", "smoke");

        var result = Assert.Single(Run().Results);
        Assert.False(result.Passed);
        Assert.Equal(["test_hidden::test_add"], result.HiddenFailed);
        Assert.Empty(result.VisibleBroken);
        Assert.Equal(
            [
                "calc.py=" + BenchTaskFolder.Calc.Length,
                "test_calc.py=" + BenchTaskFolder.VisibleTest.Length,
                "test_hidden.py=" + BenchTaskFolder.HiddenTest.Length,
            ],
            seen.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_broken_visible_test_fails_the_run_even_if_the_hidden_tests_pass()
    {
        bench.Scripts.Enqueue(BenchFixture.Fix());
        bench.Tests = _ => new Dictionary<string, bool> { ["test_calc::test_mul"] = false, ["test_hidden::test_add"] = true };

        await bench.RunAsync("run", "--suite", "smoke");

        var result = Assert.Single(Run().Results);
        Assert.False(result.Passed);
        Assert.Equal(["test_calc::test_mul"], result.VisibleBroken);
        Assert.Empty(result.HiddenFailed);
        Assert.Contains("nicht bestanden (1 sichtbare Tests kaputt)", bench.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_hidden_test_counts_as_failed()
    {
        bench.Scripts.Enqueue(BenchFixture.Fix());
        bench.Tests = _ => new Dictionary<string, bool> { ["test_calc::test_mul"] = true };

        await bench.RunAsync("run", "--suite", "smoke");

        Assert.Equal(["test_hidden::test_add"], Assert.Single(Run().Results).HiddenFailed);
    }

    [Fact]
    public async Task Tool_errors_and_denied_approvals_are_counted_from_the_transcript()
    {
        bench.Scripts.Enqueue(
        [
            BenchFixture.ToolCall("toolu_1", "read_file", new { path = "fehlt.py" }),
            BenchFixture.ToolCall("toolu_2", "write_file", new { path = ".git/hooks/pre-commit", content = "x" }),
            BenchFixture.Answer("Aufgegeben."),
        ]);

        await bench.RunAsync("run", "--suite", "smoke");

        var result = Assert.Single(Run().Results);
        Assert.Equal(2, result.ToolErrors);
        Assert.False(result.Passed);
    }

    [Fact]
    public async Task A_refusal_is_recorded_without_fallback()
    {
        bench.Scripts.Enqueue([BenchFixture.Response(Core.Llm.StopReason.Refusal)]);

        await bench.RunAsync("run", "--suite", "smoke");

        var result = Assert.Single(Run().Results);
        Assert.True(result.Refused);
        Assert.Equal("refused", result.Status);
        Assert.False(result.Passed);
        Assert.Single(bench.Models);
    }

    [Fact]
    public async Task Repetitions_run_round_by_round()
    {
        BenchTaskFolder.Write(bench.Tasks, "dev/py-fixture-two/meta.json", BenchTaskFolder.Meta.Replace(BenchTaskFolder.Id, "py-fixture-two", StringComparison.Ordinal));
        foreach (var file in new[] { "task.md", "repo/calc.py", "repo/test_calc.py", "hidden_tests/test_hidden.py", "reference/solution.patch" })
        {
            BenchTaskFolder.Write(bench.Tasks, "dev/py-fixture-two/" + file, File.ReadAllText(Path.Join(bench.TaskDirectory, file)));
        }

        var two = Werkbank.Bench.Tasks.BenchTask.Load(Path.Join(bench.Tasks, "dev", "py-fixture-two"), "dev", [])!;
        File.WriteAllText(two.Baseline, File.ReadAllText(bench.Task().Baseline).Replace(bench.Task().Hash(), two.Hash(), StringComparison.Ordinal));

        await bench.RunAsync("run", "--suite", "full");

        var order = bench.Output.ToString().Split('\n').Where(line => line.Contains(" #", StringComparison.Ordinal)).Select(line => line.Split("  ")[0]).ToList();
        Assert.Equal(["py-fixture-add #1", "py-fixture-two #1", "py-fixture-add #2", "py-fixture-two #2"], order);
        Assert.Equal(4, Run().Info.Runs);
    }

    [Fact]
    public async Task The_budget_stops_new_runs()
    {
        await bench.RunAsync("run", "--suite", "full", "--budget", "0.0001");

        var (info, results) = Run();
        Assert.Single(results);
        Assert.Equal("Budget von 0.00 USD erreicht", info.Stopped);
        Assert.Contains("Vorzeitig beendet: Budget", bench.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ctrl_c_before_the_start_writes_an_empty_run_and_exits_with_2()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exit = await BenchCli.RunAsync(["run", "--suite", "smoke", "--tasks-dir", bench.Tasks, "--results-dir", bench.Results], bench.Context(), cancelled.Token);

        Assert.Equal(BenchCli.Aborted, exit);
        var (info, results) = Run();
        Assert.Empty(results);
        Assert.Equal("Ctrl+C", info.Stopped);
        Assert.Contains("py-fixture-add  nicht gelaufen", bench.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ablation_is_named_in_the_run_id_and_stored_in_run_json()
    {
        bench.Environment["WERKBANK_DISABLED_TOOLS"] = "edit_file";
        bench.Environment["WERKBANK_PROMPT_CACHING"] = "false";
        bench.Scripts.Enqueue(BenchFixture.Fix());

        await bench.RunAsync("run", "--suite", "smoke", "--label", "whole-file");

        var (info, results) = Run();
        Assert.EndsWith("-smoke-dev-whole-file", info.RunId, StringComparison.Ordinal);
        Assert.Equal("whole-file", info.Label);
        Assert.Equal(["edit_file"], info.DisabledTools);
        Assert.False(info.PromptCaching);
        Assert.Single(results);
    }

    [Theory]
    [InlineData("Whole_File")]
    [InlineData("")]
    public async Task A_label_with_other_characters_is_refused(string label)
    {
        var exit = await bench.RunAsync("run", "--suite", "smoke", "--label", label);

        Assert.NotEqual(0, exit);
        Assert.Contains("--label", bench.Error.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(bench.Results) && Directory.GetDirectories(bench.Results).Length > 0);
    }

    [Fact]
    public async Task A_second_run_is_compared_with_the_first()
    {
        await bench.RunAsync("run", "--suite", "smoke");
        bench.Scripts.Enqueue(BenchFixture.Fix());
        await Task.Delay(1100, BenchFixture.Token);

        await bench.RunAsync("run", "--suite", "smoke");

        var runs = BenchResults.Load(bench.Results);
        Assert.Equal(2, runs.Count);
        Assert.Contains($"Ergebnis, verglichen mit {runs[0].Info.RunId}:", bench.Output.ToString(), StringComparison.Ordinal);
        Assert.Contains("py-fixture-add  1/1 (vorher 0/1)", bench.Output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("claude-code", "sk-ant-x", "WERKBANK_LLM_BACKEND=api")]
    [InlineData("replay", "sk-ant-x", "WERKBANK_LLM_BACKEND=api")]
    [InlineData("api", "", "ANTHROPIC_API_KEY fehlt")]
    public async Task Only_the_api_backend_with_a_key_measures(string backend, string key, string message)
    {
        bench.Environment["WERKBANK_LLM_BACKEND"] = backend;
        bench.Environment["ANTHROPIC_API_KEY"] = key;
        if (backend == "replay")
        {
            bench.Environment["WERKBANK_REPLAY_FILE"] = Path.Join(bench.Root, "replay.json");
        }

        var exit = await bench.RunAsync("run", "--suite", "smoke");

        Assert.Equal(BenchCli.Error, exit);
        Assert.Contains(message, bench.Error.ToString(), StringComparison.Ordinal);
        Assert.Empty(bench.Sandboxes);
        Assert.False(Directory.Exists(bench.Results));
    }

    [Fact]
    public async Task A_task_without_a_current_baseline_is_refused()
    {
        File.AppendAllText(Path.Join(bench.TaskDirectory, "task.md"), "Changed.\n");

        var exit = await bench.RunAsync("run", "--suite", "smoke");

        Assert.Equal(BenchCli.Error, exit);
        Assert.Contains("py-fixture-add: baseline.json ist veraltet", bench.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains("bench validate --set dev --task py-fixture-add", bench.Error.ToString(), StringComparison.Ordinal);
        Assert.Empty(bench.Sandboxes);
    }

    [Fact]
    public async Task The_dry_run_starts_nothing_and_shows_the_upper_bound()
    {
        bench.Environment["WERKBANK_LLM_BACKEND"] = "claude-code";

        var exit = await bench.RunAsync("run", "--suite", "full", "--dry-run");

        Assert.Equal(BenchCli.Ok, exit);
        var text = bench.Output.ToString();
        Assert.Contains("1 Aufgaben × 2 Wiederholungen = 2 Läufe.", text, StringComparison.Ordinal);
        Assert.Contains("Obergrenze: 1.00 USD.", text, StringComparison.Ordinal);
        Assert.Contains("Noch keine Schätzung", text, StringComparison.Ordinal);
        Assert.Contains("Für den echten Lauf fehlt noch: Der Bench misst nur mit WERKBANK_LLM_BACKEND=api", text, StringComparison.Ordinal);
        Assert.Empty(bench.Sandboxes);
        Assert.Empty(bench.Models);
        Assert.False(Directory.Exists(bench.Results));
    }

    [Fact]
    public async Task The_dry_run_estimates_from_earlier_runs_with_the_same_model()
    {
        bench.Scripts.Enqueue(BenchFixture.Fix());
        await bench.RunAsync("run", "--suite", "smoke");
        var cost = Run().Results.Single().CostUsd!.Value;
        bench.Output.GetStringBuilder().Clear();

        await bench.RunAsync("run", "--suite", "full", "--dry-run");

        Assert.Contains(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Schätzung aus früheren Läufen: {cost * 2:0.00} USD."), bench.Output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--repeats", "0", "--repeats muss grösser als 0 sein.")]
    [InlineData("--budget", "-1", "--budget muss grösser als 0 sein.")]
    [InlineData("--suite", "all", "all")]
    public async Task Invalid_options_are_refused(string option, string value, string message)
    {
        var exit = await bench.RunAsync("run", option, value);

        Assert.Equal(BenchCli.Error, exit);
        Assert.Contains(message, bench.Error.ToString(), StringComparison.Ordinal);
    }
}
