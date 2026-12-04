using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Tests.Shared;

namespace Werkbank.Bench.Tests;

public sealed class BenchCliTests : IDisposable
{
    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-bench-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string directory;
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private bool hiddenAlreadyPasses;
    private int runsSeen;

    public BenchCliTests()
    {
        directory = BenchTaskFolder.Create(root);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private Task<int> RunAsync(params string[] args)
    {
        var configuration = WerkbankConfiguration.Load(new Dictionary<string, string?> { ["BENCH_REPEATS"] = "2" }, []);
        return BenchCli.RunAsync(
            args,
            new BenchContext
            {
                Output = output,
                Error = error,
                Configuration = configuration,
                TestRunnerFactory = _ => new Runner(this),
            },
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Validate_writes_the_baseline_of_a_valid_task()
    {
        var exitCode = await RunAsync("validate", "--tasks-dir", root);

        Assert.Equal(BenchCli.Ok, exitCode);
        Assert.Contains("ok    py-fixture-add: 1 versteckte Tests, 1 grün im Ausgangszustand", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("1 von 1 Aufgaben gültig.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(8, runsSeen);
        var baseline = Baseline.FromJson(File.ReadAllText(Path.Join(directory, BenchTask.BaselineFile)))!;
        Assert.Equal(2, baseline.Runs);
        Assert.Equal(["test_hidden::test_add"], baseline.HiddenTests);
    }

    [Fact]
    public async Task Validate_reports_an_invalid_task_and_removes_its_old_baseline()
    {
        File.WriteAllText(Path.Join(directory, BenchTask.BaselineFile), "{}");
        hiddenAlreadyPasses = true;

        var exitCode = await RunAsync("validate", "--tasks-dir", root, "--runs", "1");

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains("FEHLER py-fixture-add:", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("  - Die versteckten Tests scheitern im Ausgangszustand nicht", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("0 von 1 Aufgaben gültig.", output.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Join(directory, BenchTask.BaselineFile)));
    }

    [Fact]
    public async Task Validate_reports_a_task_that_does_not_load_without_running_it()
    {
        File.Delete(Path.Join(directory, "task.md"));

        var exitCode = await RunAsync("validate", "--tasks-dir", root);

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains("  - task.md fehlt oder ist leer.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, runsSeen);
    }

    [Fact]
    public async Task Validate_runs_only_the_named_task()
    {
        Assert.Equal(BenchCli.Error, await RunAsync("validate", "--tasks-dir", root, "--task", "missing"));
        Assert.Contains("Aufgabe missing gibt es in", error.ToString(), StringComparison.Ordinal);

        Assert.Equal(BenchCli.Ok, await RunAsync("validate", "--tasks-dir", root, "--task", BenchTaskFolder.Id, "--runs", "1"));
    }

    [Fact]
    public async Task Validate_needs_tasks_in_the_set()
    {
        var exitCode = await RunAsync("validate", "--tasks-dir", root, "--set", "test");

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains("Keine Aufgaben in", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--runs", "0", "--runs muss grösser als 0 sein.")]
    [InlineData("--set", "prod", "prod")]
    public async Task Invalid_options_are_usage_errors(string option, string value, string expected)
    {
        var exitCode = await RunAsync("validate", "--tasks-dir", root, option, value);

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains(expected, error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, runsSeen);
    }

    [Fact]
    public async Task An_invalid_configuration_stops_validate()
    {
        var exitCode = await BenchCli.RunAsync(
            ["validate", "--tasks-dir", root],
            new BenchContext
            {
                Output = output,
                Error = error,
                Configuration = WerkbankConfiguration.Load(new Dictionary<string, string?> { ["BENCH_REPEATS"] = "0" }, []),
                TestRunnerFactory = _ => new Runner(this),
            },
            TestContext.Current.CancellationToken);

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains("BENCH_REPEATS", error.ToString(), StringComparison.Ordinal);
    }

    private sealed class Runner(BenchCliTests owner) : ITaskTestRunner
    {
        public Task<TestRun> RunAsync(BenchTask task, TaskState state, CancellationToken cancellationToken)
        {
            owner.runsSeen++;
            var hidden = owner.hiddenAlreadyPasses ? TestStatus.Passed : TestStatus.Failed;
            Dictionary<string, TestStatus> tests = state switch
            {
                TaskState.Start or TaskState.Reference => new() { ["test_calc::test_mul"] = TestStatus.Passed },
                TaskState.StartWithHidden => new() { ["test_calc::test_mul"] = TestStatus.Passed, ["test_hidden::test_add"] = hidden },
                _ => new() { ["test_calc::test_mul"] = TestStatus.Passed, ["test_hidden::test_add"] = TestStatus.Passed },
            };
            var exitCode = state == TaskState.StartWithHidden && !owner.hiddenAlreadyPasses ? 1 : 0;
            return Task.FromResult(new TestRun(exitCode, tests));
        }
    }
}
