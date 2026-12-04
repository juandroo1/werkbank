namespace Timetable;

/// <summary>The departure board of one stop.</summary>
public sealed class Board
{
    private readonly Stop _stop;
    private readonly IReadOnlyList<Departure> _departures;

    public Board(Stop stop, IReadOnlyList<Departure> departures)
    {
        _stop = stop;
        _departures = departures;
    }

    /// <summary>The next departures from <paramref name="now"/> on, soonest first.</summary>
    public IReadOnlyList<Departure> Next(TimeOnly now, int count = 5) =>
        [.. _departures.Where(d => d.Time >= now).OrderBy(d => d.Time).ThenBy(d => d.Line, StringComparer.Ordinal).Take(count)];

    public string Render(TimeOnly now) =>
        string.Join('\n', [$"{_stop.Name} ({now:HH:mm})", .. Next(now).Select(d => d.ToString())]) + "\n";
}
