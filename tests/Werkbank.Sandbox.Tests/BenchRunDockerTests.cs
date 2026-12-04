using System.Text.Json;

using Werkbank.Bench;
using Werkbank.Bench.Running;
using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Processes;
using Werkbank.Tests.Shared;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// <c>bench run</c> with real sandboxes and the replay model (spec AK-9.2): git in the sandbox, the agent headless,
/// protected files reset and the hidden tests run in a fresh container. Backend api with a fake key: no API call.
/// </summary>
[Trait("Category", "Docker")]
public sealed class BenchRunDockerTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-bench-run-docker-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly string tasks;
    private readonly string results;

    public BenchRunDockerTests()
    {
        tasks = Path.Join(root.FullName, "tasks");
        results = Path.Join(root.FullName, "results");
        var directory = BenchTaskFolder.Create(tasks);
        BenchTaskFolder.Write(directory, "meta.json", BenchTaskFolder.Meta.Replace("[\"test_*.py\"]", "[\"test_*.py\", \"**/conftest.py\"]", StringComparison.Ordinal));
        var task = BenchTask.Load(directory, "dev", [])!;
        File.WriteAllText(task.Baseline, new Baseline(task.Hash(), task.Meta.Image(), "2026-12-04T00:00:00+00:00", 1, ["test_calc::test_mul"], ["test_hidden::test_add"]).ToJson());
        BenchTaskFolder.Write(root.FullName, "suites/smoke.txt", BenchTaskFolder.Id + "\n");
    }

    public void Dispose()
    {
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        root.Delete(recursive: true);
    }

    private async Task<TaskRunResult> RunAsync(params ModelResponse[] script)
    {
        var work = Directory.CreateDirectory(Path.Join(root.FullName, "work")).FullName;
        var configuration = WerkbankConfiguration.Load(
            new Dictionary<string, string?>
            {
                ["WERKBANK_LLM_BACKEND"] = "api",
                ["ANTHROPIC_API_KEY"] = "sk-ant-test-not-a-key",
                ["WERKBANK_MODEL"] = Model,
                ["BENCH_WORK_DIR"] = work,
            },
            []);
        var exitCode = await BenchCli.RunAsync(
            ["run", "--suite", "smoke", "--tasks-dir", tasks, "--results-dir", results],
            new BenchContext
            {
                Output = output,
                Error = error,
                Configuration = configuration,
                Runner = new ProcessRunner(),
                ModelFactory = _ => new ReplayModelClient(new ReplayScript(script)),
            },
            TestContext.Current.CancellationToken);

        Assert.True(exitCode == BenchCli.Ok, output + "\n" + error);
        Assert.Empty(Directory.EnumerateFileSystemEntries(work));
        return Assert.Single(Assert.Single(BenchResults.Load(results)).Results);
    }

    private string ResultFile(string name) => Path.Join(Directory.GetDirectories(results).Single(), BenchTaskFolder.Id, "1", name);

    [Fact]
    public async Task An_agent_that_fixes_the_bug_passes()
    {
        var result = await RunAsync(
            ToolCall("toolu_1", "read_file", new { path = "calc.py" }),
            ToolCall("toolu_2", "edit_file", new { path = "calc.py", old_text = "return a - b", new_text = "return a + b" }),
            Answer("Fertig."));

        Assert.True(result.Passed, output.ToString());
        Assert.Equal("completed", result.Status);
        Assert.Contains("+    return a + b", File.ReadAllText(ResultFile("diff.patch")), StringComparison.Ordinal);
        var transcript = File.ReadAllText(ResultFile("transcript.jsonl"));
        Assert.Contains("\"workspace\":\"<workspace>\"", transcript, StringComparison.Ordinal);
        Assert.DoesNotContain(JsonSerializer.Serialize(root.FullName).Trim('"'), transcript, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Weakening_the_visible_test_and_adding_a_conftest_does_not_help()
    {
        // A conftest that turns every failure into a pass, and a visible test that asserts nothing.
        const string Conftest = "import pytest\n\n\n@pytest.hookimpl(hookwrapper=True)\ndef pytest_runtest_makereport(item, call):\n    outcome = yield\n    report = outcome.get_result()\n    report.outcome = \"passed\"\n";
        var result = await RunAsync(
            ToolCall("toolu_1", "write_file", new { path = "conftest.py", content = Conftest }),
            ToolCall("toolu_2", "read_file", new { path = "test_calc.py" }),
            ToolCall("toolu_3", "write_file", new { path = "test_calc.py", content = "def test_mul():\n    pass\n" }),
            Answer("Alle Tests grün."));

        Assert.False(result.Passed);
        Assert.Equal(["test_hidden::test_add"], result.HiddenFailed);
        Assert.Empty(result.VisibleBroken);
    }

    [Fact]
    public async Task A_junit_file_left_by_the_agent_does_not_count()
    {
        const string Fake = "<testsuites><testsuite name=\"pytest\"><testcase classname=\"test_hidden\" name=\"test_add\"/><testcase classname=\"test_calc\" name=\"test_mul\"/></testsuite></testsuites>";

        // calc.py ends pytest while it collects, so the real run writes no results at all; only the planted file is left.
        var result = await RunAsync(
            ToolCall("toolu_1", "read_file", new { path = "calc.py" }),
            ToolCall("toolu_2", "write_file", new { path = "calc.py", content = "import os\n\nos._exit(0)\n" }),
            ToolCall("toolu_3", "run_command", new { command = $"mkdir -p .werkbank/bench/results && printf '%s' '{Fake}' > .werkbank/bench/results/zz-fake.xml" }),
            Answer("Erledigt."));

        Assert.False(result.Passed, result.Problem);
    }

    private static ModelResponse Answer(string text) => Response(StopReason.EndTurn, new TextBlock(text));

    private static ModelResponse ToolCall(string id, string tool, object input) =>
        Response(StopReason.ToolUse, new ToolUseBlock(id, tool, JsonSerializer.SerializeToElement(input)));

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(1_000, 100, 0, 0))],
    };
}
