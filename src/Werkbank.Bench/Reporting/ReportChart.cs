using System.Globalization;

using ScottPlot;

namespace Werkbank.Bench.Reporting;

/// <summary>The chart of the report: pass@1 as bars with the 95 % interval, written as SVG (plan.md, decision log).</summary>
public static class ReportChart
{
    public const int Width = 720;

    public const int Height = 400;

    /// <summary>The SVG text of the chart.</summary>
    public static string Svg(IReadOnlyList<ChartBar> bars, string title)
    {
        ArgumentNullException.ThrowIfNull(bars);
        var plot = new Plot();
        var color = new Color(0x2E, 0x6F, 0x9E);
        plot.Add.Bars(bars.Select((bar, index) => new Bar
        {
            Position = index,
            Value = Safe(bar.Rate.Mean) * 100,
            FillColor = color,
            LineColor = color,
        }).ToList());

        foreach (var (bar, index) in bars.Select((bar, index) => (bar, index)))
        {
            if (double.IsNaN(bar.Rate.Low) || bar.Rate.Low == bar.Rate.High)
            {
                continue;
            }

            var interval = plot.Add.Line(index, bar.Rate.Low * 100, index, bar.Rate.High * 100);
            interval.LineWidth = 2;
            interval.LineColor = Colors.Black;
            foreach (var end in new[] { bar.Rate.Low, bar.Rate.High })
            {
                var cap = plot.Add.Line(index - 0.12, end * 100, index + 0.12, end * 100);
                cap.LineWidth = 2;
                cap.LineColor = Colors.Black;
            }
        }

        plot.Axes.Bottom.SetTicks([.. bars.Select((_, index) => (double)index)], [.. bars.Select(bar => string.Create(CultureInfo.InvariantCulture, $"{bar.Label}\n{Safe(bar.Rate.Mean) * 100:0} %"))]);
        plot.Axes.Bottom.MajorTickStyle.Length = 0;
        plot.Axes.SetLimitsY(0, 105);
        plot.Axes.SetLimitsX(-0.6, bars.Count - 0.4);
        plot.YLabel("pass@1 in %");
        plot.Title(title);
        return plot.GetSvgXml(Width, Height);
    }

    private static double Safe(double value) => double.IsNaN(value) ? 0 : value;
}
