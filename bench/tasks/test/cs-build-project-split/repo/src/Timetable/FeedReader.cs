namespace Timetable;

/// <summary>Reads the departure feed: one departure per line, "line;destination;HH:mm;platform".</summary>
public static class FeedReader
{
    public static IReadOnlyList<Departure> Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var departures = new List<Departure>();
        var number = 0;
        while (reader.ReadLine() is { } line)
        {
            number++;
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            var fields = line.Split(';');
            if (fields.Length is < 3 or > 4)
            {
                throw new FormatException($"line {number}: expected 3 or 4 fields");
            }

            var platform = fields.Length == 4 && fields[3].Trim().Length > 0 ? new Platform(fields[3].Trim()) : null;
            departures.Add(new Departure(fields[0].Trim(), fields[1].Trim(), TimeOfDayParser.Parse(fields[2]), platform));
        }

        return departures;
    }
}
