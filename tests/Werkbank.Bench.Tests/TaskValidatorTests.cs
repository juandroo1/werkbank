using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Tests.Shared;

namespace Werkbank.Bench.Tests;

public sealed class TaskValidatorTests : IDisposable
{
    private const string Visible = "test_calc::test_mul";
    private const string Hidden = "test_hidden::test_add";

    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-bench-tests-" + Guid.NewGuid().ToString("N"));
    private readonly BenchTask task;
    private readonly FakeTestRunner runner = new();
    private readonly TaskValidator validator;

    public TaskValidatorTests()
    {
        var errors = new List<string>();
        task = BenchTask.Load(BenchTaskFolder.Create(root), "dev", errors) ?? throw new InvalidOperationException(string.Join("; ", errors));
        validator = new TaskValidator(runner, new FixedTime());

        // A valid task: the hidden test fails at the start and passes with the reference.
        runner.Results[TaskState.Start] = _ => Run(0, (Visible, TestStatus.Passed));
        runner.Results[TaskState.StartWithHidden] = _ => Run(1, (Visible, TestStatus.Passed), (Hidden, TestStatus.Failed));
        runner.Results[TaskState.ReferenceWithHidden] = _ => Run(0, (Visible, TestStatus.Passed), (Hidden, TestStatus.Passed));
        runner.Results[TaskState.Reference] = _ => Run(0, (Visible, TestStatus.Passed));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static TestRun Run(int exitCode, params (string Test, TestStatus Status)[] tests) =>
        new(exitCode, tests.ToDictionary(test => test.Test, test => test.Status));

    private Task<TaskValidation> ValidateAsync(int runs = 3) =>
        validator.ValidateAsync(task, runs, null, TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_valid_task_gets_a_baseline_after_every_run_of_every_state()
    {
        var lines = new List<string>();

        var validation = await validator.ValidateAsync(task, 3, lines.Add, TestContext.Current.CancellationToken);

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors));
        var baseline = validation.Baseline!;
        Assert.Equal([Visible], baseline.GreenAtStart);
        Assert.Equal([Hidden], baseline.HiddenTests);
        Assert.Equal(3, baseline.Runs);
        Assert.Equal("werkbank/sandbox-python:3", baseline.Image);
        Assert.Equal("2026-12-04", baseline.ValidatedAt);
        Assert.Equal(task.Hash(), baseline.TaskHash);
        Assert.Equal(12, runner.Calls.Count);
        Assert.Equal(12, lines.Count);
        Assert.Contains($"{BenchTaskFolder.Id}: Ausgangszustand mit versteckten Tests, Durchlauf 2/3: Exit-Code 1, 1 grün, 1 rot", lines);
    }

    [Fact]
    public async Task A_build_failure_at_the_start_is_fine_if_the_reference_builds()
    {
        runner.Results[TaskState.Start] = _ => Run(1);
        runner.Results[TaskState.StartWithHidden] = _ => Run(1);

        var validation = await ValidateAsync();

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors));
        Assert.Empty(validation.Baseline!.GreenAtStart);
        Assert.Equal([Hidden], validation.Baseline.HiddenTests);
    }

    [Fact]
    public async Task Hidden_tests_that_already_pass_are_an_error()
    {
        runner.Results[TaskState.StartWithHidden] = _ => Run(0, (Visible, TestStatus.Passed), (Hidden, TestStatus.Passed));

        var validation = await ValidateAsync();

        Assert.Contains("Die versteckten Tests scheitern im Ausgangszustand nicht (Exit-Code 0).", validation.Errors);
        Assert.Null(validation.Baseline);
        Assert.Equal(4, runner.Calls.Count);
    }

    [Fact]
    public async Task A_failing_command_with_all_hidden_tests_green_is_still_an_error()
    {
        runner.Results[TaskState.StartWithHidden] = _ => Run(1, (Visible, TestStatus.Failed), (Hidden, TestStatus.Passed));

        var validation = await ValidateAsync();

        Assert.Contains("Die versteckten Tests scheitern im Ausgangszustand nicht (Exit-Code 1).", validation.Errors);
    }

    [Fact]
    public async Task A_reference_that_does_not_pass_the_hidden_tests_is_an_error()
    {
        runner.Results[TaskState.ReferenceWithHidden] = _ => Run(1, (Visible, TestStatus.Passed), (Hidden, TestStatus.Failed));

        var validation = await ValidateAsync();

        Assert.Contains($"Referenzlösung mit versteckten Tests ist nicht grün (Exit-Code 1; rot: {Hidden}).", validation.Errors);
    }

    [Fact]
    public async Task A_red_reference_shows_the_end_of_its_output()
    {
        var output = string.Join("\r\n", Enumerable.Range(1, 20).Select(line => $"line {line}")) + "\r\nerror CS1002: ; expected\r\n";
        runner.Results[TaskState.Reference] = _ => new TestRun(1, new Dictionary<string, TestStatus>(), Output: output);

        var validation = await ValidateAsync();

        var error = Assert.Single(validation.Errors, error => error.StartsWith("Referenzlösung ohne", StringComparison.Ordinal));
        Assert.EndsWith("\n    line 20\n    error CS1002: ; expected", error, StringComparison.Ordinal);
        Assert.DoesNotContain("line 6\n", error, StringComparison.Ordinal);
        Assert.Contains("\n    line 7\n", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reference_that_breaks_a_visible_test_is_an_error()
    {
        runner.Results[TaskState.ReferenceWithHidden] = _ => Run(0, (Visible, TestStatus.Skipped), (Hidden, TestStatus.Passed));

        var validation = await ValidateAsync();

        Assert.Contains($"Die Referenzlösung macht Tests rot, die im Ausgangszustand grün sind: {Visible}.", validation.Errors);
    }

    [Fact]
    public async Task A_reference_that_fails_without_the_hidden_tests_is_an_error()
    {
        runner.Results[TaskState.Reference] = _ => Run(1, (Visible, TestStatus.Failed));

        var validation = await ValidateAsync();

        Assert.Contains($"Referenzlösung ohne versteckte Tests ist nicht grün (Exit-Code 1; rot: {Visible}).", validation.Errors);
    }

    [Fact]
    public async Task Hidden_tests_the_results_do_not_show_are_an_error()
    {
        runner.Results[TaskState.ReferenceWithHidden] = _ => Run(0, (Visible, TestStatus.Passed));

        var validation = await ValidateAsync();

        Assert.Contains("Die versteckten Tests fügen keinen Test hinzu, den die Testergebnisse zeigen.", validation.Errors);
    }

    [Fact]
    public async Task A_problem_in_a_run_is_reported_with_its_state()
    {
        runner.Results[TaskState.Reference] = _ => new TestRun(1, new Dictionary<string, TestStatus>(), "Die Referenzlösung lässt sich nicht anwenden.");

        var validation = await ValidateAsync();

        Assert.Equal(["Referenzlösung: Die Referenzlösung lässt sich nicht anwenden."], validation.Errors);
    }

    [Fact]
    public async Task A_result_that_changes_between_runs_is_flaky()
    {
        runner.Results[TaskState.ReferenceWithHidden] = round => round == 3
            ? Run(1, (Visible, TestStatus.Passed), (Hidden, TestStatus.Failed))
            : Run(0, (Visible, TestStatus.Passed), (Hidden, TestStatus.Passed));

        var validation = await ValidateAsync();

        Assert.Equal(["Flaky: Referenzlösung mit versteckten Tests ergibt nicht in jedem Durchlauf dasselbe Ergebnis."], validation.Errors);
        Assert.Null(validation.Baseline);
    }

    [Fact]
    public async Task One_run_is_enough_when_asked_for()
    {
        var validation = await ValidateAsync(runs: 1);

        Assert.True(validation.IsValid);
        Assert.Equal(4, runner.Calls.Count);
    }

    [Fact]
    public void The_baseline_round_trips_as_json()
    {
        var baseline = new Baseline("sha256:ab", "werkbank/sandbox-python:3", "2026-12-04", 3, [Visible], [Hidden]);

        var json = baseline.ToJson();

        Assert.Contains("\"green_at_start\": [", json, StringComparison.Ordinal);
        Assert.Contains("\"hidden_tests\": [", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
        var read = Baseline.FromJson(json)!;
        Assert.Equal(baseline.TaskHash, read.TaskHash);
        Assert.Equal(baseline.GreenAtStart, read.GreenAtStart);
        Assert.Equal(baseline.HiddenTests, read.HiddenTests);
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeTestRunner : ITaskTestRunner
    {
        public Dictionary<TaskState, Func<int, TestRun>> Results { get; } = [];

        public List<TaskState> Calls { get; } = [];

        public Task<TestRun> RunAsync(BenchTask task, TaskState state, CancellationToken cancellationToken)
        {
            Calls.Add(state);
            var round = Calls.Count(call => call == state);
            return Task.FromResult(Results[state](round));
        }
    }
}
