using Werkbank.Bench.Reporting;
using Werkbank.Bench.Running;
using Werkbank.Core.Configuration;

namespace Werkbank.Bench.Tests;

public sealed class BenchStatisticsTests
{
    [Fact]
    public void All_or_nothing_gives_a_point_interval()
    {
        Assert.Equal(new Estimate(1, 1, 1), BenchStatistics.Bootstrap([1, 1, 1, 1]));
        Assert.Equal(new Estimate(0, 0, 0), BenchStatistics.Bootstrap([0, 0, 0]));
        Assert.True(double.IsNaN(BenchStatistics.Bootstrap([]).Mean));
    }

    [Fact]
    public void The_interval_surrounds_the_mean_and_is_reproducible()
    {
        double[] rates = [1, 1, 1, 0, 0, 1, 0.5, 1, 0, 1];

        var estimate = BenchStatistics.Bootstrap(rates);

        Assert.Equal(0.65, estimate.Mean, 10);
        Assert.InRange(estimate.Low, 0.3, 0.6);
        Assert.InRange(estimate.High, 0.7, 0.95);
        Assert.Equal(estimate, BenchStatistics.Bootstrap(rates));
    }

    [Fact]
    public void Paired_differences_of_identical_runs_are_exactly_zero()
    {
        double[] rates = [1, 0, 0.5, 1];

        Assert.Equal(new Estimate(0, 0, 0), BenchStatistics.PairedDifference(rates, rates));
    }

    [Fact]
    public void A_clearly_better_variant_has_an_interval_above_zero()
    {
        double[] reference = [0, 0, 0, 0, 0, 0, 0.33, 0, 1, 0];
        double[] variant = [1, 1, 1, 0.67, 1, 1, 1, 1, 1, 1];

        var difference = BenchStatistics.PairedDifference(reference, variant);

        Assert.True(difference.Low > 0, difference.ToString());
        Assert.Throws<ArgumentException>(() => BenchStatistics.PairedDifference([1], [1, 0]));
    }

    [Fact]
    public void Consistency_counts_tasks_solved_in_every_repetition()
    {
        Assert.Equal(0.5, BenchStatistics.Consistency([[true, true], [true, false], [true], [false]]));
        Assert.Equal(2.5, BenchStatistics.Median([4, 1, 2, 3]));
    }
}

/// <summary>Writes bench runs as the runner does.</summary>
internal static class ResultFolder
{
    public static BenchRunInfo Info(string id, string compaction = "client", int repeats = 2, string? stopped = null) => new()
    {
        RunId = id,
        Suite = "full",
        Set = "dev",
        Tasks = [],
        Repeats = repeats,
        Model = "claude-sonnet-5-5",
        Effort = "medium",
        Compaction = compaction,
        CompactThresholdTokens = 150_000,
        SdkVersion = "12.3.0",
        WerkbankCommit = "0123456789abcdef",
        StartedAt = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero).AddMinutes(id.Length),
        Stopped = stopped,
    };

    public static TaskRunResult Result(string task, int repetition, bool passed, string language = "python", string category = "bugfix", decimal cost = 0.1m, string status = "completed", string? problem = null) => new()
    {
        Task = task,
        Repetition = repetition,
        Language = language,
        Category = category,
        Passed = passed,
        Status = status,
        Problem = problem,
        Turns = 6,
        ToolCalls = 10,
        ToolErrors = 1,
        InputTokens = 1_000,
        OutputTokens = 500,
        CacheReadInputTokens = 3_000,
        CacheCreationInputTokens = 1_000,
        CostUsd = cost,
        DurationMs = 30_000,
    };

    public static void Write(string resultsDirectory, BenchRunInfo info, IEnumerable<TaskRunResult> results)
    {
        var directory = Path.Join(resultsDirectory, info.RunId);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Join(directory, BenchResults.RunFile), BenchResults.ToJson(info));
        foreach (var result in results)
        {
            var target = Path.Join(directory, result.Task, result.Repetition.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Join(target, BenchResults.ResultFile), BenchResults.ToJson(result));
        }
    }
}

public sealed class BenchReportTests
{
    private static readonly DateTimeOffset Generated = new(2026, 12, 4, 15, 30, 0, TimeSpan.Zero);

    private static ReportRun Single() => new(ResultFolder.Info("a"),
    [
        ResultFolder.Result("py-one", 1, true),
        ResultFolder.Result("py-one", 2, true),
        ResultFolder.Result("ts-two", 1, false, "node", "feature", status: "max_turns"),
        ResultFolder.Result("ts-two", 2, true, "node", "feature"),
        ResultFolder.Result("cs-three", 1, false, "dotnet", "feature", problem: "geschützte Datei | verändert"),
        ResultFolder.Result("cs-three", 2, false, "dotnet", "feature"),
    ]);

    [Fact]
    public void A_single_report_names_everything_ak_9_4_asks_for()
    {
        var text = BenchReport.Build([Single()], "a.svg", Generated);

        foreach (var part in new[]
        {
            "# Bench-Report a", "Erstellt am 2026-12-04 15:30", "## Konfiguration", "## Methodik", "claude-sonnet-5-5", "| medium |",
            "| 12.3.0 |", "| 2026-12-04 |", "| 0123456 |", "client ab 150'000 Tokens", "95-%-Intervall", "10'000 Stichproben",
            "![Lösungsquote mit 95-%-Intervall](a.svg)",
        })
        {
            Assert.Contains(part, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_tables_show_rates_with_intervals_per_group_and_task()
    {
        var text = BenchReport.Build([Single()], "a.svg", Generated);

        Assert.Contains("| `a` | 3 | 50 % [", text, StringComparison.Ordinal);
        Assert.Contains("| 33 % |", text, StringComparison.Ordinal);
        Assert.Contains("| bugfix | 1 | 100 % [100–100 %] |", text, StringComparison.Ordinal);
        Assert.Contains("| feature | 2 | 25 % [0–50 %] |", text, StringComparison.Ordinal);
        Assert.Contains("| dotnet | 1 | 0 % [0–0 %] |", text, StringComparison.Ordinal);
        Assert.Contains("| `ts-two` | node | feature | 1/2 | 0.100 USD | 6.0 | #1: max_turns |", text, StringComparison.Ordinal);
        Assert.Contains("#1: completed – geschützte Datei \\| verändert; #2: completed", text, StringComparison.Ordinal);
        Assert.Contains("| max_turns 1× |", text, StringComparison.Ordinal);
        Assert.Contains("| 60 % |", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stopped_run_is_marked()
    {
        var run = Single() with { Info = ResultFolder.Info("a", stopped: "Budget von 1.00 USD erreicht") };

        Assert.Contains("Lauf `a` wurde vorzeitig beendet: Budget von 1.00 USD erreicht.", BenchReport.Build([run], "a.svg", Generated), StringComparison.Ordinal);
    }

    [Fact]
    public void A_comparison_is_paired_on_the_shared_tasks()
    {
        var reference = new ReportRun(ResultFolder.Info("base"),
        [
            ResultFolder.Result("t1", 1, false), ResultFolder.Result("t2", 1, false), ResultFolder.Result("t3", 1, true), ResultFolder.Result("only-base", 1, true),
        ]);
        var variant = new ReportRun(ResultFolder.Info("off", compaction: "off"),
        [
            ResultFolder.Result("t1", 1, false, cost: 0.2m), ResultFolder.Result("t2", 1, false, cost: 0.2m), ResultFolder.Result("t3", 1, true, cost: 0.2m),
        ]);

        var text = BenchReport.Build([reference, variant], "c.svg", Generated);

        Assert.Contains("# Bench-Vergleich base / off", text, StringComparison.Ordinal);
        Assert.Contains("Verglichen werden die 3 Aufgaben, die in allen Läufen vorkommen.", text, StringComparison.Ordinal);
        Assert.Contains("Nicht verglichen aus `base`: `only-base`.", text, StringComparison.Ordinal);
        Assert.Contains("| `off` | Kompaktierung off | 0 Pkt. [0 bis 0] | +0.100 USD [+0.100 bis +0.100] | kein belegter Unterschied (Intervall enthält 0) |", text, StringComparison.Ordinal);
        Assert.Contains("| `t3` | 1/1 | 1/1 |", text, StringComparison.Ordinal);
        Assert.Contains("## Details `off`", text, StringComparison.Ordinal);
        Assert.Equal(["base", "off"], BenchReport.Chart([reference, variant]).Select(bar => bar.Label));
        Assert.Equal(1 / 3.0, BenchReport.Chart([reference, variant])[0].Rate.Mean, 10);
    }

    [Fact]
    public void An_ablation_is_named_in_the_configuration_and_the_differences()
    {
        var reference = ResultFolder.Info("a");
        var wholeFile = reference with { RunId = "b", Label = "whole-file", DisabledTools = ["edit_file"] };
        var noCache = reference with { RunId = "c", PromptCaching = false };

        Assert.Equal("–", BenchReport.Ablation(reference));
        Assert.Equal("Ablation ohne edit_file", BenchReport.Differences(reference, wholeFile));
        Assert.Equal("Ablation ohne Caching", BenchReport.Differences(reference, noCache));
        Assert.False(reference.SameConfiguration(wholeFile));
        Assert.False(reference.SameConfiguration(noCache));

        var markdown = BenchReport.Build([new ReportRun(wholeFile, [ResultFolder.Result("py-one", 1, true)])], "chart.svg", DateTimeOffset.UnixEpoch);
        Assert.Contains("| ohne edit_file |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void The_cost_without_caching_puts_every_input_token_at_the_base_price()
    {
        var price = Core.Llm.Costs.ModelPricing.Default.PriceOf("claude-sonnet-5-5")!;
        var results = new[] { ResultFolder.Result("py-one", 1, true), ResultFolder.Result("py-one", 2, true) };

        var cost = BenchReport.WithoutCaching("claude-sonnet-5-5", results);

        Assert.Equal(2 * (((5_000 * price.Input) + (500 * price.Output)) / 1_000_000m), cost);
        Assert.Null(BenchReport.WithoutCaching("unknown-model", results));
    }

    [Fact]
    public void Differences_name_every_changed_setting()
    {
        var reference = ResultFolder.Info("a");
        var variant = reference with { Model = "claude-opus-5-5", Effort = "high", WerkbankCommit = "fedcba9876" };

        Assert.Equal("gleiche Konfiguration", BenchReport.Differences(reference, reference with { RunId = "b" }));
        Assert.Equal("Modell claude-opus-5-5, Effort high, Werkbank fedcba9", BenchReport.Differences(reference, variant));
    }

    [Fact]
    public void The_chart_of_one_run_has_a_bar_per_category_and_one_overall()
    {
        var bars = BenchReport.Chart([Single()]);

        Assert.Equal(["bugfix", "feature", "gesamt"], bars.Select(bar => bar.Label));
        Assert.Equal(0.5, bars[^1].Rate.Mean, 10);
    }

    [Fact]
    public void The_chart_is_written_as_svg()
    {
        var svg = ReportChart.Svg(BenchReport.Chart([Single()]), "Lösungsquote nach Kategorie");

        Assert.Contains("<svg xmlns", svg, StringComparison.Ordinal);
        Assert.Contains("</svg>", svg, StringComparison.Ordinal);
    }

    [Fact]
    public void Selection_takes_the_newest_run_or_the_given_ones_in_order()
    {
        var older = (ResultFolder.Info("a"), (IReadOnlyList<TaskRunResult>)[ResultFolder.Result("t", 1, true)]);
        var newer = (ResultFolder.Info("bb"), (IReadOnlyList<TaskRunResult>)[ResultFolder.Result("t", 1, true)]);
        var empty = (ResultFolder.Info("ccc"), (IReadOnlyList<TaskRunResult>)[]);

        Assert.Equal(["bb"], BenchReport.Select([older, newer, empty], [], "r").Runs.Select(run => run.Id));
        Assert.Equal(["bb", "a"], BenchReport.Select([older, newer], ["bb", "a"], "r").Runs.Select(run => run.Id));
        Assert.Equal("Keine Bench-Läufe in r.", BenchReport.Select([], [], "r").Error);
        Assert.Equal("Lauf x gibt es in r nicht.", BenchReport.Select([older], ["x"], "r").Error);
        Assert.Equal("Lauf ccc hat keine Ergebnisse.", BenchReport.Select([empty], ["ccc"], "r").Error);
        Assert.Equal("Lauf a ist doppelt angegeben.", BenchReport.Select([older], ["a", "a"], "r").Error);
        Assert.Equal("compare-bb-a", BenchReport.DefaultName(BenchReport.Select([older, newer], ["bb", "a"], "r").Runs));
    }
}

public sealed class ReportCliTests : IDisposable
{
    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-report-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private string Results => Path.Join(root, "results");

    private Task<int> RunAsync(params string[] args) =>
        BenchCli.RunAsync(
            ["report", "--results-dir", Results, .. args],
            new BenchContext { Output = output, Error = error, Configuration = WerkbankConfiguration.Load(new Dictionary<string, string?>(), []) },
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task Writes_the_report_and_the_chart()
    {
        ResultFolder.Write(Results, ResultFolder.Info("20261204-100000"), [ResultFolder.Result("t", 1, true), ResultFolder.Result("u", 1, false)]);
        Directory.CreateDirectory(Path.Join(Results, "security-20261204-160229"));
        var markdown = Path.Join(root, "reports", "r.md");

        var exit = await RunAsync("--out", markdown);

        Assert.True(exit == BenchCli.Ok, error.ToString());
        Assert.Contains("# Bench-Report 20261204-100000", await File.ReadAllTextAsync(markdown, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("<svg xmlns", await File.ReadAllTextAsync(Path.Join(root, "reports", "r.svg"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("r.md", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_runs_it_fails_with_a_message()
    {
        Assert.Equal(BenchCli.Error, await RunAsync());
        Assert.Contains("Keine Bench-Läufe in", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_run_fails()
    {
        ResultFolder.Write(Results, ResultFolder.Info("a"), [ResultFolder.Result("t", 1, true)]);

        Assert.Equal(BenchCli.Error, await RunAsync("--run", "b"));
        Assert.Contains("Lauf b gibt es in", error.ToString(), StringComparison.Ordinal);
    }
}
