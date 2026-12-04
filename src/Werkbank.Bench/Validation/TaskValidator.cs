using System.Text.Json;
using System.Text.Json.Serialization;

using Werkbank.Bench.Tasks;

namespace Werkbank.Bench.Validation;

/// <summary><c>baseline.json</c>: what <c>bench validate</c> found out about a task.</summary>
/// <param name="TaskHash">Hash of the task files (<see cref="BenchTask.Hash"/>); a changed task needs a new validation.</param>
/// <param name="GreenAtStart">Tests that pass before any change (spec AK-9.5).</param>
/// <param name="HiddenTests">Tests that only the hidden test files add.</param>
public sealed record Baseline(
    string TaskHash,
    string Image,
    string ValidatedAt,
    int Runs,
    IReadOnlyList<string> GreenAtStart,
    IReadOnlyList<string> HiddenTests)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options).ReplaceLineEndings("\n") + "\n";

    public static Baseline? FromJson(string json) => JsonSerializer.Deserialize<Baseline>(json, Options);
}

/// <summary>The outcome for one task: a baseline, or the reasons it is not valid.</summary>
public sealed record TaskValidation(string Id, IReadOnlyList<string> Errors, Baseline? Baseline)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// <c>bench validate</c> (spec AK-9.5, plan.md, section 8). Four states, each tested <c>runs</c> times in a fresh
/// sandbox: the start (gives the tests green at start), the start with the hidden tests (must fail), the reference with
/// the hidden tests (all green) and the reference alone (the difference gives the hidden tests). Every run of a state
/// must give the same result, otherwise the task is flaky.
/// </summary>
public sealed class TaskValidator(ITaskTestRunner runner, TimeProvider time)
{
    private const int TailLines = 15;

    private static readonly TaskState[] States = [TaskState.Start, TaskState.StartWithHidden, TaskState.ReferenceWithHidden, TaskState.Reference];

    /// <param name="progress">Receives a line per test run.</param>
    public async Task<TaskValidation> ValidateAsync(BenchTask task, int runs, Action<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);

        var results = States.ToDictionary(state => state, _ => new List<TestRun>());
        for (var round = 1; round <= runs; round++)
        {
            foreach (var state in States)
            {
                var run = await runner.RunAsync(task, state, cancellationToken);
                progress?.Invoke($"{task.Id}: {Describe(state)}, Durchlauf {round}/{runs}: {Summary(run)}");
                results[state].Add(run);
            }

            // A task that is wrong after the first round needs no more rounds.
            var errors = Check(results.ToDictionary(pair => pair.Key, pair => pair.Value[0]), out _, out _);
            if (errors.Count > 0)
            {
                return new TaskValidation(task.Id, errors, null);
            }
        }

        var flaky = States
            .Where(state => results[state].Skip(1).Any(run => !Same(run, results[state][0])))
            .Select(state => $"Flaky: {Describe(state)} ergibt nicht in jedem Durchlauf dasselbe Ergebnis.")
            .ToList();
        if (flaky.Count > 0)
        {
            return new TaskValidation(task.Id, flaky, null);
        }

        Check(results.ToDictionary(pair => pair.Key, pair => pair.Value[0]), out var green, out var hidden);
        var baseline = new Baseline(
            task.Hash(),
            task.Meta.Image(),
            time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            runs,
            green,
            hidden);
        return new TaskValidation(task.Id, [], baseline);
    }

    /// <summary>The rules on one result per state.</summary>
    internal static List<string> Check(IReadOnlyDictionary<TaskState, TestRun> runs, out IReadOnlyList<string> green, out IReadOnlyList<string> hidden)
    {
        var errors = new List<string>();
        var start = runs[TaskState.Start];
        var startWithHidden = runs[TaskState.StartWithHidden];
        var reference = runs[TaskState.Reference];
        var referenceWithHidden = runs[TaskState.ReferenceWithHidden];

        green = Passed(start);
        hidden = [.. referenceWithHidden.Tests.Keys.Except(reference.Tests.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        foreach (var state in States)
        {
            if (runs[state].Problem is { } problem)
            {
                errors.Add($"{Describe(state)}: {problem}{Tail(runs[state])}");
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        if (referenceWithHidden.ExitCode != 0 || Failed(referenceWithHidden).Count > 0)
        {
            errors.Add($"Referenzlösung mit versteckten Tests ist nicht grün (Exit-Code {referenceWithHidden.ExitCode}; rot: {List(Failed(referenceWithHidden))}).{Tail(referenceWithHidden)}");
        }

        if (reference.ExitCode != 0 || Failed(reference).Count > 0)
        {
            errors.Add($"Referenzlösung ohne versteckte Tests ist nicht grün (Exit-Code {reference.ExitCode}; rot: {List(Failed(reference))}).{Tail(reference)}");
        }

        var broken = green.Where(test => !IsPassed(referenceWithHidden, test)).ToList();
        if (broken.Count > 0)
        {
            errors.Add($"Die Referenzlösung macht Tests rot, die im Ausgangszustand grün sind: {List(broken)}.");
        }

        if (hidden.Count == 0)
        {
            errors.Add("Die versteckten Tests fügen keinen Test hinzu, den die Testergebnisse zeigen.");
        }

        var hiddenPassing = hidden.Where(test => IsPassed(startWithHidden, test)).ToList();
        if (startWithHidden.ExitCode == 0 || (hidden.Count > 0 && hiddenPassing.Count == hidden.Count))
        {
            errors.Add($"Die versteckten Tests scheitern im Ausgangszustand nicht (Exit-Code {startWithHidden.ExitCode}).");
        }

        return errors;
    }

    /// <summary>The end of the output, so a build error in a task is visible without running it by hand.</summary>
    private static string Tail(TestRun run)
    {
        var lines = run.Output.ReplaceLineEndings("\n").TrimEnd().Split('\n').Where(line => line.Length > 0).TakeLast(TailLines).ToList();
        return lines.Count == 0 ? "" : "\n    " + string.Join("\n    ", lines);
    }

    private static List<string> Passed(TestRun run) =>
        [.. run.Tests.Where(pair => pair.Value == TestStatus.Passed).Select(pair => pair.Key).Order(StringComparer.Ordinal)];

    private static List<string> Failed(TestRun run) =>
        [.. run.Tests.Where(pair => pair.Value == TestStatus.Failed).Select(pair => pair.Key).Order(StringComparer.Ordinal)];

    private static bool IsPassed(TestRun run, string test) => run.Tests.TryGetValue(test, out var status) && status == TestStatus.Passed;

    private static bool Same(TestRun a, TestRun b) =>
        (a.ExitCode == 0) == (b.ExitCode == 0)
        && a.Problem == b.Problem
        && a.Tests.Count == b.Tests.Count
        && a.Tests.All(pair => b.Tests.TryGetValue(pair.Key, out var status) && status == pair.Value);

    private static string List(IReadOnlyCollection<string> tests) => tests.Count == 0 ? "keine" : string.Join(", ", tests.Take(10)) + (tests.Count > 10 ? $" und {tests.Count - 10} weitere" : "");

    private static string Summary(TestRun run) =>
        run.Problem ?? $"Exit-Code {run.ExitCode}, {run.Tests.Count(pair => pair.Value == TestStatus.Passed)} grün, {run.Tests.Count(pair => pair.Value == TestStatus.Failed)} rot";

    internal static string Describe(TaskState state) => state switch
    {
        TaskState.Start => "Ausgangszustand",
        TaskState.StartWithHidden => "Ausgangszustand mit versteckten Tests",
        TaskState.Reference => "Referenzlösung",
        _ => "Referenzlösung mit versteckten Tests",
    };
}
