using System.Globalization;
using System.Text;

using Lines.Model;

namespace Lines.Processing;

/// <summary>The summary the planning team reads: size of the network and the busiest stops.</summary>
public static class NetworkReport
{
    public static string Render(Network network, int top = 10)
    {
        ArgumentNullException.ThrowIfNull(network);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Lines: {network.Lines.Count}\n");
        text.Append(CultureInfo.InvariantCulture, $"Stops: {network.Stops.Count}\n");
        foreach (var mode in Enum.GetValues<Mode>())
        {
            text.Append(CultureInfo.InvariantCulture, $"  {mode}: {network.Lines.Count(line => line.Mode == mode)} lines\n");
        }

        text.Append("Busiest stops:\n");
        foreach (var stop in network.Stops
                     .OrderByDescending(stop => network.LinesAt(stop).Count)
                     .ThenBy(stop => stop, StringComparer.Ordinal)
                     .Take(top))
        {
            text.Append(CultureInfo.InvariantCulture, $"  {stop} ({network.LinesAt(stop).Count} lines)\n");
        }

        return text.ToString();
    }
}
