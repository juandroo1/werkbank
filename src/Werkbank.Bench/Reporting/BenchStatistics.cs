namespace Werkbank.Bench.Reporting;

/// <summary>A mean with its 95 % bootstrap interval.</summary>
public sealed record Estimate(double Mean, double Low, double High);

/// <summary>
/// The statistics of plan.md, section 8: pass@1 per task as the mean over the repetitions, the 95 % interval by
/// bootstrap over the tasks, and paired differences between variants on the same tasks.
/// </summary>
public static class BenchStatistics
{
    /// <summary>Number of bootstrap samples.</summary>
    public const int Samples = 10_000;

    /// <summary>Fixed seed: the same results give the same report (plan.md, decision log).</summary>
    public const int Seed = 4242;

    /// <summary>The mean of <paramref name="values"/> (one per task) with a percentile bootstrap interval.</summary>
    public static Estimate Bootstrap(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            return new Estimate(double.NaN, double.NaN, double.NaN);
        }

        var mean = values.Average();
        if (values.Count == 1 || values.All(value => value == values[0]))
        {
            return new Estimate(mean, mean, mean);
        }

        var random = new Random(Seed);
        var means = new double[Samples];
        for (var sample = 0; sample < Samples; sample++)
        {
            var sum = 0.0;
            for (var draw = 0; draw < values.Count; draw++)
            {
                sum += values[random.Next(values.Count)];
            }

            means[sample] = sum / values.Count;
        }

        Array.Sort(means);
        return new Estimate(mean, Percentile(means, 0.025), Percentile(means, 0.975));
    }

    /// <summary>The paired difference <c>variant − reference</c> per task, with its bootstrap interval.</summary>
    public static Estimate PairedDifference(IReadOnlyList<double> reference, IReadOnlyList<double> variant)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(variant);
        if (reference.Count != variant.Count)
        {
            throw new ArgumentException("Gepaarte Werte brauchen gleich viele Aufgaben.", nameof(variant));
        }

        return Bootstrap([.. reference.Zip(variant, (a, b) => b - a)]);
    }

    /// <summary>Share of the tasks solved in every repetition (plan.md, section 8).</summary>
    public static double Consistency(IEnumerable<IReadOnlyList<bool>> repetitionsPerTask)
    {
        var tasks = repetitionsPerTask.ToList();
        return tasks.Count == 0 ? double.NaN : tasks.Count(runs => runs.Count > 0 && runs.All(passed => passed)) / (double)tasks.Count;
    }

    /// <summary>The median, or NaN without values.</summary>
    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length == 0)
        {
            return double.NaN;
        }

        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static double Percentile(double[] sorted, double share)
    {
        var position = share * (sorted.Length - 1);
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        return sorted[lower] + ((sorted[upper] - sorted[lower]) * (position - lower));
    }
}
