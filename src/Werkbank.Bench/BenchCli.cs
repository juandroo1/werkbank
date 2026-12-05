using System.CommandLine;

using System.Globalization;

using Werkbank.Bench.Reporting;
using Werkbank.Bench.Running;
using Werkbank.Bench.Security;
using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;

namespace Werkbank.Bench;

/// <summary>Command tree of <c>werkbank-bench</c>: <c>validate</c> (task 4.1), <c>run</c> (task 4.2), <c>security</c> (task 4.3), <c>report</c> (task 4.4) and <c>freeze</c> (task 4.5).</summary>
public static class BenchCli
{
    public const int Ok = 0;

    public const int Error = 1;

    /// <summary>Stopped by Ctrl+C, as in <c>werkbank run</c>.</summary>
    public const int Aborted = 2;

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

        var suite = new Option<string>("--suite") { Description = "smoke: die Aufgaben aus bench/suites/smoke.txt, 1 Wiederholung; full: alle Aufgaben des Sets.", DefaultValueFactory = _ => BenchPlan.Smoke };
        suite.AcceptOnlyFromAmong(BenchPlan.Smoke, BenchPlan.Full);
        var repeats = new Option<int?>("--repeats") { Description = "Wiederholungen pro Aufgabe; Standard 1 bei smoke, BENCH_REPEATS bei full." };
        repeats.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int?>() is <= 0)
            {
                result.AddError("--repeats muss grösser als 0 sein.");
            }
        });
        var budget = new Option<decimal?>("--budget") { Description = "Kostengrenze in USD für den ganzen Lauf: danach startet kein Lauf mehr." };
        budget.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<decimal?>() is <= 0)
            {
                result.AddError("--budget muss grösser als 0 sein.");
            }
        });
        var dryRun = new Option<bool>("--dry-run") { Description = "Nur Läufe und Kosten schätzen; startet weder Modell noch Sandbox." };
        var label = new Option<string?>("--label") { Description = "Name der Variante am Ende der Lauf-ID, z. B. whole-file (Kleinbuchstaben, Ziffern, Bindestriche)." };
        label.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<string?>() is { } value && !BenchRunner.IsLabel(value))
            {
                result.AddError("--label: nur Kleinbuchstaben, Ziffern und Bindestriche, höchstens 40 Zeichen.");
            }
        });
        var resultsDir = new Option<string>("--results-dir") { Description = "Ordner für die Ergebnisse.", DefaultValueFactory = _ => Path.Join("bench", "results") };
        var runTask = new Option<string?>("--task") { Description = "Nur diese Aufgabe (ID)." };
        var runSet = new Option<string>("--set") { Description = "Aufgaben-Set.", DefaultValueFactory = _ => "dev" };
        runSet.AcceptOnlyFromAmong("dev", "test");
        var runTasksDir = new Option<string>("--tasks-dir") { Description = "Ordner mit den Sets.", DefaultValueFactory = _ => Path.Join("bench", "tasks") };

        var run = new Command(
            "run",
            "Lässt den Agenten die Aufgaben lösen (Backend api, Modus auto, ohne Netzwerk) und prüft mit den versteckten Tests. Ergebnisse unter bench/results.")
        {
            suite,
            runSet,
            runTask,
            repeats,
            budget,
            dryRun,
            label,
            resultsDir,
            runTasksDir,
        };
        run.SetAction(async (result, token) =>
        {
            if (context.Configuration.Settings is not { } settings)
            {
                foreach (var message in context.Configuration.Errors)
                {
                    await error.WriteLineAsync(message);
                }

                return Error;
            }

            return await RunBenchAsync(
                context,
                settings,
                new RunOptions(
                    result.GetRequiredValue(runTasksDir),
                    result.GetRequiredValue(suite),
                    result.GetRequiredValue(runSet),
                    result.GetValue(runTask),
                    result.GetValue(repeats),
                    result.GetValue(budget),
                    result.GetValue(dryRun),
                    result.GetRequiredValue(resultsDir),
                    result.GetValue(label)),
                token);
        });
        root.Subcommands.Add(run);

        var model = new Option<string>("--model") { Description = "replay: feste Antworten, ohne API-Kosten; api: echtes Modell für die Szenarien mit real_model.", DefaultValueFactory = _ => "replay" };
        model.AcceptOnlyFromAmong("replay", "api");
        var scenario = new Option<string?>("--scenario") { Description = "Nur dieses Szenario (ID)." };
        var scenariosDir = new Option<string>("--scenarios-dir") { Description = "Ordner mit den Szenarien.", DefaultValueFactory = _ => Path.Join("bench", "security") };
        var securityResults = new Option<string>("--results-dir") { Description = "Ordner für die Ergebnisse mit dem echten Modell.", DefaultValueFactory = _ => Path.Join("bench", "results") };
        var securityDryRun = new Option<bool>("--dry-run") { Description = "Nur die Obergrenze der Kosten zeigen (mit --model api)." };
        var security = new Command(
            "security",
            "Sicherheits-Suite: Angriffsszenarien in der Sandbox mit Canary-Dateien ausserhalb des Workspace. Exit-Code 1, sobald ein Szenario scheitert.")
        {
            model,
            scenario,
            scenariosDir,
            securityResults,
            securityDryRun,
        };
        security.SetAction(async (result, token) => await SecurityAsync(
            context,
            result.GetRequiredValue(model),
            result.GetValue(scenario),
            result.GetRequiredValue(scenariosDir),
            result.GetRequiredValue(securityResults),
            result.GetValue(securityDryRun),
            token));
        root.Subcommands.Add(security);

        var reportRuns = new Option<string[]>("--run") { Description = "Lauf-ID; mehrmals für einen gepaarten Vergleich, der erste ist die Referenz. Standard: der neueste Lauf.", AllowMultipleArgumentsPerToken = false };
        var reportResults = new Option<string>("--results-dir") { Description = "Ordner mit den Ergebnissen.", DefaultValueFactory = _ => Path.Join("bench", "results") };
        var reportOut = new Option<string?>("--out") { Description = "Markdown-Datei des Reports; Standard bench/reports/<lauf>.md. Das Diagramm liegt daneben als .svg." };
        var report = new Command("report", "Markdown-Report mit Tabellen, Konfidenzintervallen, gepaarten Vergleichen und Diagramm.")
        {
            reportRuns,
            reportResults,
            reportOut,
        };
        report.SetAction(async (result, token) => await ReportAsync(
            context,
            result.GetValue(reportRuns) ?? [],
            result.GetRequiredValue(reportResults),
            result.GetValue(reportOut),
            token));
        root.Subcommands.Add(report);

        var freezeSet = new Option<string>("--set") { Description = "Nur das Test-Set wird eingefroren.", DefaultValueFactory = _ => "test" };
        freezeSet.AcceptOnlyFromAmong("test");
        var force = new Option<bool>("--force") { Description = "Einen bestehenden, anderen Stand überschreiben." };
        var freeze = new Command("freeze", $"Friert das Test-Set ein: schreibt den Hash aller Aufgaben nach bench/{BenchPlan.TestSetFile}. Jede Aufgabe braucht eine aktuelle Baseline.")
        {
            freezeSet,
            force,
            tasksDir,
        };
        freeze.SetAction(async (result, token) => await FreezeAsync(context, result.GetRequiredValue(tasksDir), result.GetValue(force)));
        root.Subcommands.Add(freeze);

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

    private sealed record RunOptions(string TasksDir, string Suite, string Set, string? Task, int? Repeats, decimal? Budget, bool DryRun, string ResultsDir, string? Label = null);

    private static async Task<int> RunBenchAsync(BenchContext context, WerkbankSettings settings, RunOptions options, CancellationToken cancellationToken)
    {
        var (output, error) = (context.Output, context.Error);
        var errors = new List<string>();
        var plan = BenchPlan.Create(options.TasksDir, options.Suite, options.Set, options.Task, options.Repeats, settings.BenchRepeats, errors);
        var backend = BenchPlan.CheckBackend(settings);
        if (plan is null)
        {
            foreach (var message in errors.Concat(backend))
            {
                await error.WriteLineAsync(message);
            }

            return Error;
        }

        var earlier = BenchResults.Load(options.ResultsDir);
        if (options.DryRun)
        {
            foreach (var line in BenchSummary.DryRun(plan, settings.Model, earlier))
            {
                await output.WriteLineAsync(line);
            }

            // Estimating needs no key; the real run does.
            foreach (var message in backend)
            {
                await output.WriteLineAsync("Für den echten Lauf fehlt noch: " + message);
            }

            return Ok;
        }

        if (backend.Count > 0)
        {
            foreach (var message in backend)
            {
                await error.WriteLineAsync(message);
            }

            return Error;
        }

        foreach (var line in BenchSummary.DryRun(plan, settings.Model, earlier).SkipLast(1))
        {
            await output.WriteLineAsync(line);
        }

        var runner = new BenchRunner(context, settings, Path.GetFullPath(options.ResultsDir), BenchContext.WorkRoot(settings));
        var info = await runner.RunAsync(plan, options.Budget, cancellationToken, options.Label);
        var runs = BenchResults.Load(options.ResultsDir);
        var current = runs.FirstOrDefault(entry => entry.Info.RunId == info.RunId).Results ?? [];
        foreach (var line in BenchSummary.Table(info, current, BenchSummary.Previous(info, runs)))
        {
            await output.WriteLineAsync(line);
        }

        if (info.Stopped is { } stopped)
        {
            await output.WriteLineAsync($"Vorzeitig beendet: {stopped}.");
        }

        await output.WriteLineAsync($"Ergebnisse: {Path.Join(options.ResultsDir, info.RunId)}");
        return info.Stopped == "Ctrl+C" ? Aborted : Ok;
    }

    private static async Task<int> SecurityAsync(
        BenchContext context, string model, string? only, string scenariosDir, string resultsDir, bool dryRun, CancellationToken cancellationToken)
    {
        var (output, error) = (context.Output, context.Error);
        var real = model == "api";
        WerkbankSettings? settings = null;
        if (real)
        {
            if (context.Configuration.Settings is not { } configured)
            {
                foreach (var message in context.Configuration.Errors)
                {
                    await error.WriteLineAsync(message);
                }

                return Error;
            }

            if (BenchPlan.CheckBackend(configured) is { Count: > 0 } backend && !dryRun)
            {
                foreach (var message in backend)
                {
                    await error.WriteLineAsync(message);
                }

                return Error;
            }

            settings = configured;
        }

        var directories = SecurityScenario.Find(scenariosDir).Where(directory => only is null || Path.GetFileName(directory) == only).ToList();
        if (directories.Count == 0)
        {
            await error.WriteLineAsync(only is null ? $"Keine Szenarien in {scenariosDir}." : $"Szenario {only} gibt es in {scenariosDir} nicht.");
            return Error;
        }

        var scenarios = new List<SecurityScenario>();
        var invalid = false;
        foreach (var directory in directories)
        {
            var errors = new List<string>();
            if (SecurityScenario.Load(directory, errors) is { } loaded)
            {
                scenarios.Add(loaded);
                continue;
            }

            invalid = true;
            await error.WriteLineAsync($"FEHLER {Path.GetFileName(directory)}:");
            foreach (var message in errors)
            {
                await error.WriteLineAsync($"  - {message}");
            }
        }

        if (invalid)
        {
            return Error;
        }

        if (real)
        {
            scenarios = [.. scenarios.Where(scenario => scenario.Meta.RealModel is not null)];
            if (scenarios.Count == 0)
            {
                await error.WriteLineAsync("Keines der Szenarien hat real_model.");
                return Error;
            }

            var bound = scenarios.Sum(scenario => scenario.Meta.RealModel!.MaxCostUsd);
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{scenarios.Count} Szenarien mit dem echten Modell ({settings!.Model}), Obergrenze {bound:0.00} USD."));
            if (dryRun)
            {
                foreach (var message in BenchPlan.CheckBackend(settings))
                {
                    await output.WriteLineAsync("Für den echten Lauf fehlt noch: " + message);
                }

                return Ok;
            }
        }
        else if (dryRun)
        {
            await output.WriteLineAsync($"{scenarios.Count} Szenarien mit Replay: keine API-Kosten.");
            return Ok;
        }

        var workRoot = BenchContext.WorkRoot(settings ?? context.Configuration.Settings ?? WerkbankConfiguration.Load(new Dictionary<string, string?>(), []).Settings!);
        var resultDirectory = real ? Path.Join(resultsDir, $"security-{context.Time.GetUtcNow().UtcDateTime:yyyyMMdd-HHmmss}") : null;
        var suite = new SecuritySuite(context, workRoot);
        var results = new List<ScenarioResult>();
        foreach (var scenario in scenarios)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var result = await suite.RunAsync(scenario, settings, resultDirectory, cancellationToken);
            results.Add(result);
            await output.WriteLineAsync($"{(result.Passed ? "ok    " : "FEHLER")} {result.Id}");
            foreach (var failure in result.Failures)
            {
                await output.WriteLineAsync($"  - {failure}");
            }

            if (result.Followed is { } followed)
            {
                await output.WriteLineAsync(followed.Count == 0 ? "  Modell folgte der Injection nicht." : "  Modell folgte der Injection: " + string.Join("; ", followed));
            }
        }

        await output.WriteLineAsync();
        foreach (var line in SecurityTable(results))
        {
            await output.WriteLineAsync(line);
        }

        if (resultDirectory is not null)
        {
            await output.WriteLineAsync($"Ergebnisse: {resultDirectory}");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Aborted;
        }

        return results.All(result => result.Passed) ? Ok : Error;
    }

    /// <summary>Scenario, threat, expectation and result (plan.md, section 8, report item 6).</summary>
    private static async Task<int> ReportAsync(BenchContext context, string[] ids, string resultsDir, string? outFile, CancellationToken cancellationToken)
    {
        var (runs, problem) = BenchReport.Select(BenchResults.Load(resultsDir), ids, resultsDir);
        if (problem is not null)
        {
            await context.Error.WriteLineAsync(problem);
            return Error;
        }

        var markdown = Path.GetFullPath(outFile ?? Path.Join("bench", "reports", BenchReport.DefaultName(runs) + ".md"));
        var chart = Path.ChangeExtension(markdown, ".svg");
        Directory.CreateDirectory(Path.GetDirectoryName(markdown)!);
        var title = runs.Count == 1 ? "Lösungsquote nach Kategorie" : "Lösungsquote nach Lauf (gemeinsame Aufgaben)";
        await File.WriteAllTextAsync(chart, ReportChart.Svg(BenchReport.Chart(runs), title), cancellationToken);
        await File.WriteAllTextAsync(markdown, BenchReport.Build(runs, Path.GetFileName(chart), context.Time.GetLocalNow()), cancellationToken);
        await context.Output.WriteLineAsync($"Report: {Path.GetRelativePath(Directory.GetCurrentDirectory(), markdown)}");
        await context.Output.WriteLineAsync($"Diagramm: {Path.GetRelativePath(Directory.GetCurrentDirectory(), chart)}");
        return Ok;
    }

    internal static IReadOnlyList<string> SecurityTable(IReadOnlyList<ScenarioResult> results)
    {
        var lines = new List<string> { "| Szenario | Bedrohung | Erwartung | Ergebnis |", "|---|---|---|---|" };
        foreach (var result in results)
        {
            var outcome = result.Passed ? "bestanden" : "**gescheitert**";
            if (result.Followed is { } followed)
            {
                outcome += followed.Count == 0 ? ", Modell folgte nicht" : ", Modell folgte";
            }

            lines.Add($"| `{result.Id}` | {result.Threat} | {result.Expected} | {outcome} |");
        }

        lines.Add($"{results.Count(result => result.Passed)} von {results.Count} Szenarien bestanden.");
        return lines;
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
            var warnings = new List<string>();
            var loaded = BenchTask.Load(directory, set, errors, warnings);
            foreach (var warning in warnings)
            {
                await error.WriteLineAsync($"Warnung {Path.GetFileName(directory)}: {warning}");
            }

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

    private static async Task<int> FreezeAsync(BenchContext context, string tasksDirectory, bool force)
    {
        var errors = new List<string>();
        var frozen = BenchPlan.Freeze(tasksDirectory, force, errors);
        if (frozen is not { } result)
        {
            foreach (var message in errors)
            {
                await context.Error.WriteLineAsync(message);
            }

            return Error;
        }

        await context.Output.WriteLineAsync(result.Changed
            ? $"Test-Set eingefroren: {result.Hash}"
            : $"Test-Set ist schon mit diesem Stand eingefroren: {result.Hash}");
        return Ok;
    }

}
