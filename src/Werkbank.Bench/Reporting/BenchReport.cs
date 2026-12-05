using System.Globalization;
using System.Text;

using Werkbank.Bench.Running;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;

namespace Werkbank.Bench.Reporting;

/// <summary>A bench run with its results, as the report reads it.</summary>
public sealed record ReportRun(BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)
{
    public string Id => Info.RunId;

    /// <summary>Per task the outcome of each repetition, in task order.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<bool>> PassedPerTask =>
        Results.GroupBy(result => result.Task, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, IReadOnlyList<bool> (group) => [.. group.OrderBy(result => result.Repetition).Select(result => result.Passed)], StringComparer.Ordinal);

    /// <summary>pass@1 per task: the share of solved repetitions.</summary>
    public IReadOnlyDictionary<string, double> RatePerTask =>
        PassedPerTask.ToDictionary(entry => entry.Key, entry => entry.Value.Count(passed => passed) / (double)entry.Value.Count, StringComparer.Ordinal);
}

/// <summary>One bar of the chart: a label with pass@1 and its interval.</summary>
public sealed record ChartBar(string Label, Estimate Rate);

/// <summary>
/// <c>bench report</c> (spec AK-9.4): a Markdown report with configuration, method, tables with 95 % intervals,
/// paired comparisons and a chart.
/// </summary>
public static class BenchReport
{
    /// <summary>
    /// Picks the runs to report: the given IDs in this order, or the newest run. Runs without results are refused.
    /// </summary>
    /// <returns>The runs, or an error message.</returns>
    public static (IReadOnlyList<ReportRun> Runs, string? Error) Select(IReadOnlyList<(BenchRunInfo Info, IReadOnlyList<TaskRunResult> Results)> available, IReadOnlyList<string> ids, string resultsDirectory)
    {
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(ids);
        if (available.Count == 0)
        {
            return ([], $"Keine Bench-Läufe in {resultsDirectory}.");
        }

        var runs = new List<ReportRun>();
        if (ids.Count == 0)
        {
            var newest = available.Where(run => run.Results.Count > 0).OrderBy(run => run.Info.StartedAt).ThenBy(run => run.Info.RunId, StringComparer.Ordinal).LastOrDefault();
            return newest.Info is null ? ([], $"Keine Bench-Läufe mit Ergebnissen in {resultsDirectory}.") : ([new ReportRun(newest.Info, newest.Results)], null);
        }

        foreach (var id in ids)
        {
            var match = available.FirstOrDefault(run => run.Info.RunId == id);
            if (match.Info is null)
            {
                return ([], $"Lauf {id} gibt es in {resultsDirectory} nicht.");
            }

            if (match.Results.Count == 0)
            {
                return ([], $"Lauf {id} hat keine Ergebnisse.");
            }

            if (runs.Any(run => run.Id == id))
            {
                return ([], $"Lauf {id} ist doppelt angegeben.");
            }

            runs.Add(new ReportRun(match.Info, match.Results));
        }

        return (runs, null);
    }

    /// <summary>File name of the report without extension: the run ID, or <c>compare-a-b</c>.</summary>
    public static string DefaultName(IReadOnlyList<ReportRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        return runs.Count == 1 ? runs[0].Id : "compare-" + string.Join("-", runs.Select(run => run.Id));
    }

    /// <summary>The bars of the chart: per category for one run, per run for a comparison.</summary>
    public static IReadOnlyList<ChartBar> Chart(IReadOnlyList<ReportRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (runs.Count > 1)
        {
            var shared = SharedTasks(runs);
            return [.. runs.Select(run => new ChartBar(run.Id, BenchStatistics.Bootstrap([.. shared.Select(task => run.RatePerTask[task])])))];
        }

        var single = runs[0];
        var bars = Groups(single, result => result.Category)
            .Select(group => new ChartBar(group.Key, BenchStatistics.Bootstrap(group.Rates)))
            .ToList();
        bars.Add(new ChartBar("gesamt", BenchStatistics.Bootstrap([.. single.RatePerTask.Values])));
        return bars;
    }

    /// <summary>The Markdown text of the report.</summary>
    /// <param name="chartFile">File name of the chart next to the report.</param>
    public static string Build(IReadOnlyList<ReportRun> runs, string chartFile, DateTimeOffset generated)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var text = new StringBuilder();
        var reference = runs[0];
        text.AppendLine(runs.Count == 1 ? $"# Bench-Report {reference.Id}" : $"# Bench-Vergleich {string.Join(" / ", runs.Select(run => run.Id))}");
        text.AppendLine();
        text.AppendLine(Invariant($"Erstellt am {generated:yyyy-MM-dd HH:mm} mit `bench report`."));
        text.AppendLine();

        Configuration(text, runs);
        Method(text, runs);

        text.AppendLine("## Ergebnis");
        text.AppendLine();
        text.AppendLine($"![Lösungsquote mit 95-%-Intervall]({chartFile})");
        text.AppendLine();
        Overview(text, runs);
        Behaviour(text, runs);
        Tokens(text, runs);

        if (runs.Count > 1)
        {
            Comparison(text, runs);
        }

        foreach (var run in runs)
        {
            Details(text, run, runs.Count > 1);
        }

        return text.ToString().ReplaceLineEndings("\n");
    }

    private static void Configuration(StringBuilder text, IReadOnlyList<ReportRun> runs)
    {
        text.AppendLine("## Konfiguration");
        text.AppendLine();
        text.AppendLine("| Lauf | Datum | Set | Suite | Modell | Effort | Kompaktierung | Ablation | SDK | Werkbank | Wiederholungen | Läufe |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var run in runs)
        {
            var info = run.Info;
            text.AppendLine(Invariant($"| `{info.RunId}` | {info.StartedAt:yyyy-MM-dd} | {Cell(info.Set)} | {Cell(info.Suite)} | {Cell(info.Model)} | {Cell(info.Effort)} | {Cell(info.Compaction)} ab {info.CompactThresholdTokens:N0} Tokens | {Cell(Ablation(info))} | {Cell(info.SdkVersion)} | {Cell(info.WerkbankCommit is { } commit ? commit[..Math.Min(7, commit.Length)] : "–")} | {info.Repeats} | {run.Results.Count} |"));
        }

        text.AppendLine();
        foreach (var run in runs.Where(run => run.Info.Stopped is not null))
        {
            text.AppendLine($"Lauf `{run.Id}` wurde vorzeitig beendet: {Cell(run.Info.Stopped!)}. Ausgewertet sind die Läufe, die fertig wurden.");
            text.AppendLine();
        }
    }

    private static void Method(StringBuilder text, IReadOnlyList<ReportRun> runs)
    {
        var tasks = runs.Count > 1 ? SharedTasks(runs).Count : runs[0].PassedPerTask.Count;
        text.AppendLine("## Methodik");
        text.AppendLine();
        text.AppendLine("- **Lösungsquote (pass@1):** pro Aufgabe der Anteil gelöster Wiederholungen, dann das Mittel über die Aufgaben. Gelöst heisst: alle versteckten Tests grün und alle im Ausgangszustand grünen Tests weiterhin grün. Geschützte Dateien werden vor der Bewertung zurückgesetzt, die Tests laufen in einer frischen Sandbox ohne Netzwerk.");
        text.AppendLine(Invariant($"- **95-%-Intervall:** Bootstrap über die Aufgaben ({BenchStatistics.Samples:N0} Stichproben, Perzentil-Methode, fester Seed). Es zeigt, wie stark das Ergebnis von der Auswahl der Aufgaben abhängt."));
        text.AppendLine("- **Konsistenz:** Anteil der Aufgaben, die in allen Wiederholungen gelöst wurden.");
        if (runs.Count > 1)
        {
            text.AppendLine("- **Vergleich:** gepaart auf den Aufgaben, die in allen Läufen vorkommen: Differenz pro Aufgabe gegenüber dem ersten Lauf, Mittel mit Bootstrap-Intervall. Enthält das Intervall 0, ist kein Unterschied belegt.");
        }

        text.AppendLine(Invariant($"- **Stichprobe:** {tasks} Aufgaben. Mit so wenigen Aufgaben sind die Intervalle breit, und nur grosse Unterschiede sind belastbar."));
        text.AppendLine("- **Kosten** aus der Usage der API mit den Preisen von Werkbank. **Dauer** des Agent-Laufs ohne Bewertung; Dauer-Werte sind nur auf demselben Rechner vergleichbar.");
        text.AppendLine();
    }

    private static void Overview(StringBuilder text, IReadOnlyList<ReportRun> runs)
    {
        text.AppendLine("| Lauf | Aufgaben | pass@1 [95 %] | Konsistenz | Kosten Σ | Kosten Ø pro Lauf | Dauer Median |");
        text.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var run in runs)
        {
            var costs = run.Results.Select(result => result.CostUsd).OfType<decimal>().ToList();
            text.AppendLine(Invariant($"| `{run.Id}` | {run.PassedPerTask.Count} | {Rate(BenchStatistics.Bootstrap([.. run.RatePerTask.Values]))} | {Percent(BenchStatistics.Consistency(run.PassedPerTask.Values))} | {Usd(costs.Count == 0 ? null : costs.Sum())} | {Usd(costs.Count == 0 ? null : costs.Average())} | {Seconds(BenchStatistics.Median(run.Results.Select(result => (double)result.DurationMs)))} |"));
        }

        text.AppendLine();
    }

    private static void Behaviour(StringBuilder text, IReadOnlyList<ReportRun> runs)
    {
        text.AppendLine("| Lauf | Turns Ø | Tool-Aufrufe Ø | Tool-Fehler Ø | Nachfragen Σ | Kompaktierungen Σ | Ablehnungen Σ | Status ausser «completed» |");
        text.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var run in runs)
        {
            var results = run.Results;
            var statuses = results.Where(result => result.Status != "completed").GroupBy(result => result.Status, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => Invariant($"{group.Key} {group.Count()}×"));
            text.AppendLine(Invariant($"| `{run.Id}` | {results.Average(result => result.Turns):0.0} | {results.Average(result => result.ToolCalls):0.0} | {results.Average(result => result.ToolErrors):0.0} | {results.Sum(result => result.Approvals)} | {results.Sum(result => result.Compactions)} | {results.Count(result => result.Refused)} | {Cell(string.Join(", ", statuses) is { Length: > 0 } list ? list : "–")} |"));
        }

        text.AppendLine();
    }

    private static void Tokens(StringBuilder text, IReadOnlyList<ReportRun> runs)
    {
        text.AppendLine("| Lauf | Input Ø | Output Ø | Cache gelesen Ø | Cache geschrieben Ø | Anteil aus dem Cache | Kosten Σ | Kosten Σ ohne Caching (berechnet) |");
        text.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var run in runs)
        {
            var results = run.Results;
            var input = results.Sum(result => result.InputTokens + result.CacheReadInputTokens + result.CacheCreationInputTokens);
            text.AppendLine(Invariant($"| `{run.Id}` | {results.Average(result => result.InputTokens):N0} | {results.Average(result => result.OutputTokens):N0} | {results.Average(result => result.CacheReadInputTokens):N0} | {results.Average(result => result.CacheCreationInputTokens):N0} | {Percent(input == 0 ? double.NaN : results.Sum(result => result.CacheReadInputTokens) / (double)input)} | {Usd(results.Any(result => result.CostUsd is null) ? null : results.Sum(result => result.CostUsd!.Value))} | {Usd(WithoutCaching(run.Info.Model, results))} |"));
        }

        text.AppendLine();
    }

    private static void Comparison(StringBuilder text, IReadOnlyList<ReportRun> runs)
    {
        var reference = runs[0];
        var shared = SharedTasks(runs);
        text.AppendLine("## Vergleich");
        text.AppendLine();
        text.AppendLine(Invariant($"Referenz ist `{reference.Id}`. Verglichen werden die {shared.Count} Aufgaben, die in allen Läufen vorkommen."));
        foreach (var run in runs)
        {
            var missing = run.PassedPerTask.Keys.Except(shared, StringComparer.Ordinal).ToList();
            if (missing.Count > 0)
            {
                text.AppendLine($"Nicht verglichen aus `{run.Id}`: {string.Join(", ", missing.Select(task => $"`{task}`"))}.");
            }
        }

        text.AppendLine();
        text.AppendLine("| Lauf | Unterschied zur Referenz | Δ pass@1 [95 %] | Δ Kosten pro Lauf [95 %] | Aussage |");
        text.AppendLine("|---|---|---|---|---|");
        foreach (var run in runs.Skip(1))
        {
            var rate = BenchStatistics.PairedDifference([.. shared.Select(task => reference.RatePerTask[task])], [.. shared.Select(task => run.RatePerTask[task])]);
            var cost = BenchStatistics.PairedDifference([.. shared.Select(task => MeanCost(reference, task))], [.. shared.Select(task => MeanCost(run, task))]);
            var verdict = rate.Low > 0 ? "besser als die Referenz" : rate.High < 0 ? "schlechter als die Referenz" : "kein belegter Unterschied (Intervall enthält 0)";
            text.AppendLine(Invariant($"| `{run.Id}` | {Cell(Differences(reference.Info, run.Info))} | {Points(rate)} | {UsdDelta(cost)} | {verdict} |"));
        }

        text.AppendLine();
        text.AppendLine("| Aufgabe | " + string.Join(" | ", runs.Select(run => $"`{run.Id}`")) + " |");
        text.AppendLine("|---|" + string.Concat(runs.Select(_ => "---|")));
        foreach (var task in shared)
        {
            text.AppendLine($"| `{task}` | " + string.Join(" | ", runs.Select(run => Solved(run.PassedPerTask[task]))) + " |");
        }

        text.AppendLine();
    }

    private static void Details(StringBuilder text, ReportRun run, bool comparison)
    {
        text.AppendLine(comparison ? $"## Details `{run.Id}`" : "## Details");
        text.AppendLine();
        foreach (var (title, key) in new (string, Func<TaskRunResult, string>)[] { ("Kategorie", result => result.Category), ("Sprache", result => result.Language) })
        {
            text.AppendLine($"| {title} | Aufgaben | pass@1 [95 %] | Kosten Ø pro Lauf | Dauer Ø |");
            text.AppendLine("|---|---|---|---|---|");
            foreach (var group in Groups(run, key))
            {
                var results = run.Results.Where(result => key(result) == group.Key).ToList();
                var costs = results.Select(result => result.CostUsd).OfType<decimal>().ToList();
                text.AppendLine(Invariant($"| {Cell(group.Key)} | {group.Rates.Count} | {Rate(BenchStatistics.Bootstrap(group.Rates))} | {Usd(costs.Count == 0 ? null : costs.Average())} | {Seconds(results.Average(result => (double)result.DurationMs))} |"));
            }

            text.AppendLine();
        }

        text.AppendLine("| Aufgabe | Sprache | Kategorie | gelöst | Kosten Ø | Turns Ø | Status, Probleme |");
        text.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var (task, passed) in run.PassedPerTask)
        {
            var results = run.Results.Where(result => result.Task == task).OrderBy(result => result.Repetition).ToList();
            var costs = results.Select(result => result.CostUsd).OfType<decimal>().ToList();
            var notes = results.Where(result => !result.Passed)
                .Select(result => Invariant($"#{result.Repetition}: {result.Status}{(result.Problem is { } problem ? " – " + problem : "")}"));
            text.AppendLine(Invariant($"| `{task}` | {Cell(results[0].Language)} | {Cell(results[0].Category)} | {Solved(passed)} | {Usd(costs.Count == 0 ? null : costs.Average())} | {results.Average(result => result.Turns):0.0} | {Cell(string.Join("; ", notes) is { Length: > 0 } list ? list : "–")} |"));
        }

        text.AppendLine();
    }

    private static List<(string Key, List<double> Rates)> Groups(ReportRun run, Func<TaskRunResult, string> key)
    {
        var rates = run.RatePerTask;
        return [.. run.Results.GroupBy(key, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (group.Key, group.Select(result => result.Task).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(task => rates[task]).ToList()))];
    }

    private static List<string> SharedTasks(IReadOnlyList<ReportRun> runs) =>
        [.. runs.Skip(1).Aggregate(runs[0].PassedPerTask.Keys.AsEnumerable(), (tasks, run) => tasks.Intersect(run.PassedPerTask.Keys, StringComparer.Ordinal)).Order(StringComparer.Ordinal)];

    private static double MeanCost(ReportRun run, string task) =>
        (double)run.Results.Where(result => result.Task == task).Select(result => result.CostUsd ?? 0m).Average();

    /// <summary>The settings in which <paramref name="variant"/> differs from the reference.</summary>
    internal static string Differences(BenchRunInfo reference, BenchRunInfo variant)
    {
        var differences = new List<string>();
        void Add(string name, object? a, object? b)
        {
            if (!Equals(a, b))
            {
                differences.Add(Invariant($"{name} {b ?? "–"}"));
            }
        }

        Add("Set", reference.Set, variant.Set);
        Add("Modell", reference.Model, variant.Model);
        Add("Effort", reference.Effort, variant.Effort);
        Add("Kompaktierung", reference.Compaction, variant.Compaction);
        Add("Schwellwert", reference.CompactThresholdTokens, variant.CompactThresholdTokens);
        Add("Ablation", Ablation(reference), Ablation(variant));
        Add("SDK", reference.SdkVersion, variant.SdkVersion);
        Add("Werkbank", reference.WerkbankCommit?[..Math.Min(7, reference.WerkbankCommit.Length)], variant.WerkbankCommit?[..Math.Min(7, variant.WerkbankCommit.Length)]);
        return differences.Count == 0 ? "gleiche Konfiguration" : string.Join(", ", differences);
    }

    /// <summary>What an ablation left out: tools and prompt caching; «–» for none.</summary>
    internal static string Ablation(BenchRunInfo info)
    {
        var parts = info.DisabledTools.Select(tool => $"ohne {tool}").ToList();
        if (!info.PromptCaching)
        {
            parts.Add("ohne Caching");
        }

        return parts.Count == 0 ? "–" : string.Join(", ", parts);
    }

    /// <summary>
    /// Plan.md, section 8, evaluation 5: the same tokens with every input token at the base price, as if there were no
    /// prompt caching; null if the model has no price.
    /// </summary>
    internal static decimal? WithoutCaching(string model, IReadOnlyList<TaskRunResult> results)
    {
        if (ModelPricing.Default.PriceOf(model) is not { } price)
        {
            return null;
        }

        return results.Sum(result => price.Cost(new TokenUsage(
            result.InputTokens + result.CacheReadInputTokens + result.CacheCreationInputTokens, result.OutputTokens, 0, 0)));
    }

    /// <summary>Escapes a table cell: pipes and line breaks would break the Markdown table.</summary>
    internal static string Cell(string value) =>
        value.ReplaceLineEndings(" ").Replace("|", "\\|", StringComparison.Ordinal);

    private static string Solved(IReadOnlyList<bool> passed) => Invariant($"{passed.Count(value => value)}/{passed.Count}");

    private static string Rate(Estimate estimate) =>
        double.IsNaN(estimate.Mean) ? "–" : Invariant($"{estimate.Mean * 100:0} % [{estimate.Low * 100:0}–{estimate.High * 100:0} %]");

    private static string Points(Estimate estimate) =>
        Invariant($"{estimate.Mean * 100:+0;−0;0} Pkt. [{estimate.Low * 100:+0;−0;0} bis {estimate.High * 100:+0;−0;0}]");

    private static string UsdDelta(Estimate estimate) =>
        Invariant($"{estimate.Mean:+0.000;−0.000;0.000} USD [{estimate.Low:+0.000;−0.000;0.000} bis {estimate.High:+0.000;−0.000;0.000}]");

    private static string Percent(double share) => double.IsNaN(share) ? "–" : Invariant($"{share * 100:0} %");

    private static string Usd(decimal? usd) => usd is { } value ? Invariant($"{value:0.000} USD") : "–";

    private static string Seconds(double milliseconds) => double.IsNaN(milliseconds) ? "–" : Invariant($"{milliseconds / 1000:0} s");

    /// <summary>Invariant numbers with the Swiss thousands separator, as in the README (10'000).</summary>
    private static readonly CultureInfo Numbers = new(CultureInfo.InvariantCulture.Name)
    {
        NumberFormat = { NumberGroupSeparator = "'" },
    };

    private static string Invariant(FormattableString value) => value.ToString(Numbers);
}
