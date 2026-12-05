namespace Lines.Model;

/// <summary>All lines and the stops they serve. Stop names are the normalized names.</summary>
public sealed class Network
{
    private readonly Dictionary<string, SortedSet<string>> _linesAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedSet<string>> _neighbors = new(StringComparer.Ordinal);

    public Network(IEnumerable<Line> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Lines = [.. lines.OrderBy(line => line.Id, StringComparer.Ordinal)];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in Lines)
        {
            if (!ids.Add(line.Id))
            {
                throw new InvalidDataException($"line {line.Id} is defined twice");
            }

            StopCall? previous = null;
            foreach (var call in line.Stops)
            {
                Set(_linesAt, call.Stop).Add(line.Id);
                if (previous is not null && previous.Stop != call.Stop)
                {
                    Set(_neighbors, previous.Stop).Add(call.Stop);
                    Set(_neighbors, call.Stop).Add(previous.Stop);
                }

                previous = call;
            }
        }

        Stops = [.. _linesAt.Keys.Order(StringComparer.Ordinal)];
    }

    public IReadOnlyList<Line> Lines { get; }

    /// <summary>The stops, sorted by name.</summary>
    public IReadOnlyList<string> Stops { get; }

    /// <summary>The ids of the lines that call at <paramref name="stop"/>, sorted; empty for an unknown stop.</summary>
    public IReadOnlyList<string> LinesAt(string stop) =>
        _linesAt.TryGetValue(stop, out var lines) ? [.. lines] : [];

    /// <summary>The stops right before or after <paramref name="stop"/> on some line, sorted.</summary>
    public IReadOnlyList<string> Neighbors(string stop) =>
        _neighbors.TryGetValue(stop, out var stops) ? [.. stops] : [];

    private static SortedSet<string> Set(Dictionary<string, SortedSet<string>> map, string key)
    {
        if (!map.TryGetValue(key, out var set))
        {
            set = new SortedSet<string>(StringComparer.Ordinal);
            map[key] = set;
        }

        return set;
    }
}
