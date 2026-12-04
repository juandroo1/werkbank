using System.Globalization;

namespace Werkbank.Bench.Running;

/// <summary>Estimate before a run and the table after it, with the comparison to the last run (spec AK-9.3).</summary>
public static class BenchSummary
{
    /// <summary>
    /// Plan.md, decision log: the upper bound from <c>max_cost_usd</c>; an estimate only from earlier runs with the
    /// same model, as the mean cost per task.
    /// </summary>
    public static IReadOnlyList<string> DryRun(BenchPlan plan, string model, IReadOnlyList<(BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)> earlier)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(earlier);

        var lines = new List<string>
        {
            Invariant($"Suite {plan.Suite}, Set {plan.Set}, Modell {model}: {plan.Tasks.Count} Aufgaben × {plan.Repeats} Wiederholungen = {plan.Runs} Läufe."),
        };

        var measured = earlier.Where(run => run.Info.Model == model).SelectMany(run => run.Results).Where(result => result.CostUsd is not null).ToList();
        decimal estimate = 0;
        var estimated = 0;
        foreach (var task in plan.Tasks)
        {
            var costs = measured.Where(result => result.Task == task.Id).Select(result => result.CostUsd!.Value).ToList();
            if (costs.Count > 0)
            {
                estimate += costs.Average() * plan.Repeats;
                estimated++;
            }

            var mean = costs.Count > 0 ? Invariant($"bisher {costs.Average():0.00} USD im Mittel aus {costs.Count} Läufen") : "noch keine Messung";
            lines.Add(Invariant($"  {task.Id}: höchstens {task.Meta.MaxCostUsd:0.00} USD pro Lauf, {mean}"));
        }

        lines.Add(Invariant($"Obergrenze: {plan.UpperBoundUsd:0.00} USD."));
        lines.Add(estimated == plan.Tasks.Count
            ? Invariant($"Schätzung aus früheren Läufen: {estimate:0.00} USD.")
            : estimated == 0
                ? "Noch keine Schätzung, nur die Obergrenze: es gibt keine früheren Läufe mit diesem Modell."
                : Invariant($"Schätzung nur für {estimated} von {plan.Tasks.Count} Aufgaben: {estimate:0.00} USD, dazu die Obergrenze der übrigen."));
        lines.Add("Dry-Run: kein Modell und keine Sandbox wurden gestartet.");
        return lines;
    }

    /// <summary>The newest earlier run with the same configuration, if any.</summary>
    public static (BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)? Previous(
        BenchRunInfo current, IReadOnlyList<(BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)> earlier)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(earlier);
        var match = earlier.Where(run => run.Info.RunId != current.RunId && run.Info.SameConfiguration(current)).ToList();
        return match.Count == 0 ? null : match[^1];
    }

    /// <summary>One line per task: solved, mean cost and duration; with the change against the previous run.</summary>
    public static IReadOnlyList<string> Table(
        BenchRunInfo info, IReadOnlyList<TaskRunResult> results, (BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)? previous)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(results);

        var lines = new List<string>();
        lines.Add(previous is { } before ? $"Ergebnis, verglichen mit {before.Info.RunId}:" : "Ergebnis (kein früherer Lauf mit derselben Konfiguration):");
        var width = info.Tasks.Count == 0 ? 0 : info.Tasks.Max(task => task.Length);
        foreach (var task in info.Tasks)
        {
            var mine = results.Where(result => result.Task == task).ToList();
            if (mine.Count == 0)
            {
                lines.Add($"  {task.PadRight(width)}  nicht gelaufen");
                continue;
            }

            var line = Invariant($"  {task.PadRight(width)}  {mine.Count(result => result.Passed)}/{mine.Count}");
            var old = previous?.Results.Where(result => result.Task == task).ToList();
            if (old is { Count: > 0 })
            {
                line += Invariant($" (vorher {old.Count(result => result.Passed)}/{old.Count})");
            }

            line += "  " + CostWithChange(Mean(mine), old is { Count: > 0 } ? Mean(old) : null);
            line += Invariant($"  {mine.Average(result => result.DurationMs) / 1000.0:0} s");
            lines.Add(line);
        }

        var total = Invariant($"Gesamt: {results.Count(result => result.Passed)} von {results.Count} Läufen bestanden, {results.Sum(result => result.CostUsd ?? 0m):0.00} USD");
        if (previous is { } prior)
        {
            total += Invariant($" (vorher {prior.Results.Count(result => result.Passed)} von {prior.Results.Count}, {prior.Results.Sum(result => result.CostUsd ?? 0m):0.00} USD)");
        }

        lines.Add(total + ".");
        if (results.Any(result => result.CostUsd is null))
        {
            lines.Add("Hinweis: Für einige Läufe fehlen Kosten (unbekannter Preis des Modells); sie zählen mit 0.");
        }

        return lines;
    }

    private static decimal? Mean(List<TaskRunResult> results)
    {
        var costs = results.Where(result => result.CostUsd is not null).Select(result => result.CostUsd!.Value).ToList();
        return costs.Count == 0 ? null : costs.Average();
    }

    private static string CostWithChange(decimal? cost, decimal? before)
    {
        if (cost is not { } now)
        {
            return "– USD";
        }

        if (before is not { } then)
        {
            return Invariant($"{now:0.00} USD");
        }

        var change = now - then;
        var sign = change < 0 ? "−" : "+";
        return Invariant($"{now:0.00} USD ({sign}{Math.Abs(change):0.00})");
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
