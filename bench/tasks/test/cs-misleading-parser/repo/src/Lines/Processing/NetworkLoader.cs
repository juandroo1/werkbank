using Lines.Model;
using Lines.Syntax;

namespace Lines.Processing;

/// <summary>Reads all line files of a directory and builds the network.</summary>
public static class NetworkLoader
{
    public static Network LoadDirectory(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*.line").Order(StringComparer.Ordinal);
        var lines = new List<Line>();
        foreach (var file in files)
        {
            IReadOnlyList<ParsedLine> parsed;
            try
            {
                parsed = Parser.Parse(File.ReadAllText(file));
            }
            catch (LineFileException error)
            {
                throw new LineFileException($"{Path.GetFileName(file)}:{error.Message}", error);
            }

            lines.AddRange(parsed.Select(Build));
        }

        return new Network(lines);
    }

    public static Line Build(ParsedLine parsed)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        return new Line(
            parsed.Id,
            parsed.Name,
            parsed.Operator,
            parsed.Mode,
            [.. parsed.Stops.Select(stop => new StopCall(Normalizer.Normalize(stop.Name), stop.Minute))]);
    }
}
