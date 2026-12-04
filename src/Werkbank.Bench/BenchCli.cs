using System.CommandLine;

using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;

namespace Werkbank.Bench;

/// <summary>What the bench commands need from outside; tests pass their own.</summary>
public sealed class BenchContext
{
    public required TextWriter Output { get; init; }

    public required TextWriter Error { get; init; }

    public required ConfigurationResult Configuration { get; init; }

    /// <summary>Starts docker on the host; only the sandbox manager uses it.</summary>
    public IProcessRunner? Runner { get; init; }

    /// <summary>Runs the tests of a task; by default in Docker sandboxes.</summary>
    public Func<WerkbankSettings, ITaskTestRunner>? TestRunnerFactory { get; init; }

    public TimeProvider Time { get; init; } = TimeProvider.System;

    internal ITaskTestRunner CreateTestRunner(WerkbankSettings settings)
    {
        if (TestRunnerFactory is { } factory)
        {
            return factory(settings);
        }

        var manager = new SandboxManager(Runner ?? throw new InvalidOperationException("Runner fehlt."));
        var cleaned = false;
        // Default as in .env.example: bench/work, ignored by git.
        var workRoot = Path.GetFullPath(settings.BenchWorkDir is { Length: > 0 } configured ? configured : Path.Join("bench", "work"));
        Directory.CreateDirectory(workRoot);
        return new SandboxTaskTestRunner(
            async (workspace, options, token) =>
            {
                if (!cleaned)
                {
                    await manager.CleanupOrphansAsync(token);
                    cleaned = true;
                }

                // Bench tasks never get network (plan.md, section 6).
                return await manager.StartAsync(SessionId.New(Time), workspace, options with { AllowNetwork = false }, token);
            },
            workRoot);
    }
}

/// <summary>Command tree of <c>werkbank-bench</c>; for now <c>validate</c> (task 4.1).</summary>
public static class BenchCli
{
    public const int Ok = 0;

    public const int Error = 1;

    public static async Task<int> RunAsync(string[] args, BenchContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (output, error) = (context.Output, context.Error);

        var root = new RootCommand("Werkbank Bench: Aufgaben mit versteckten Tests, an denen der Agent gemessen wird.");

        var set = new Option<string>("--set") { Description = "Aufgaben-Set.", DefaultValueFactory = _ => "dev" };
        set.AcceptOnlyFromAmong("dev", "test");
        var task = new Option<string?>("--task") { Description = "Nur diese Aufgabe (ID)." };
        var runs = new Option<int?>("--runs") { Description = "Durchläufe pro Zustand; Standard BENCH_REPEATS (3)." };
        runs.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int?>() is <= 0)
            {
                result.AddError("--runs muss grösser als 0 sein.");
            }
        });
        var tasksDir = new Option<string>("--tasks-dir") { Description = "Ordner mit den Sets.", DefaultValueFactory = _ => Path.Join("bench", "tasks") };

        var validate = new Command(
            "validate",
            "Prüft die Aufgaben: versteckte Tests scheitern im Ausgangszustand, mit der Referenzlösung ist alles grün, in jedem Durchlauf, ohne Netzwerk. Schreibt baseline.json.")
        {
            set,
            task,
            runs,
            tasksDir,
        };
        validate.SetAction(async (result, token) =>
        {
            if (context.Configuration.Settings is not { } settings)
            {
                foreach (var message in context.Configuration.Errors)
                {
                    await error.WriteLineAsync(message);
                }

                return Error;
            }

            return await ValidateAsync(
                context,
                settings,
                result.GetRequiredValue(tasksDir),
                result.GetRequiredValue(set),
                result.GetValue(task),
                result.GetValue(runs) ?? settings.BenchRepeats,
                token);
        });
        root.Subcommands.Add(validate);

        var parseResult = root.Parse(args);
        if (parseResult.Errors.Count > 0)
        {
            foreach (var parseError in parseResult.Errors)
            {
                await error.WriteLineAsync(parseError.Message);
            }

            await error.WriteLineAsync("Hilfe mit --help.");
            return Error;
        }

        return await parseResult.InvokeAsync(new InvocationConfiguration { Output = output, Error = error }, cancellationToken);
    }

    private static async Task<int> ValidateAsync(
        BenchContext context, WerkbankSettings settings, string tasksDir, string set, string? only, int runs, CancellationToken cancellationToken)
    {
        var (output, error) = (context.Output, context.Error);
        var directories = BenchTask.Find(tasksDir, set)
            .Where(directory => only is null || Path.GetFileName(directory) == only)
            .ToList();
        if (directories.Count == 0)
        {
            await error.WriteLineAsync(only is null
                ? $"Keine Aufgaben in {Path.Join(tasksDir, set)}."
                : $"Aufgabe {only} gibt es in {Path.Join(tasksDir, set)} nicht.");
            return Error;
        }

        var validator = new TaskValidator(context.CreateTestRunner(settings), context.Time);
        var failed = 0;
        foreach (var directory in directories)
        {
            var errors = new List<string>();
            var loaded = BenchTask.Load(directory, set, errors);
            TaskValidation validation;
            if (loaded is null)
            {
                validation = new TaskValidation(Path.GetFileName(directory), errors, null);
            }
            else
            {
                await output.WriteLineAsync($"{loaded.Id}: {runs} Durchläufe in {loaded.Meta.Image()} …");
                validation = await validator.ValidateAsync(loaded, runs, line => error.WriteLine(line), cancellationToken);
                if (validation.Baseline is { } baseline)
                {
                    await File.WriteAllTextAsync(loaded.Baseline, baseline.ToJson(), cancellationToken);
                }
                else
                {
                    // A baseline that no longer holds must not be used by the runner.
                    File.Delete(loaded.Baseline);
                }
            }

            if (validation.IsValid)
            {
                var baseline = validation.Baseline!;
                await output.WriteLineAsync(
                    $"ok    {validation.Id}: {baseline.HiddenTests.Count} versteckte Tests, {baseline.GreenAtStart.Count} grün im Ausgangszustand");
            }
            else
            {
                failed++;
                await output.WriteLineAsync($"FEHLER {validation.Id}:");
                foreach (var message in validation.Errors)
                {
                    await output.WriteLineAsync($"  - {message}");
                }
            }
        }

        await output.WriteLineAsync($"{directories.Count - failed} von {directories.Count} Aufgaben gültig.");
        return failed == 0 ? Ok : Error;
    }
}
