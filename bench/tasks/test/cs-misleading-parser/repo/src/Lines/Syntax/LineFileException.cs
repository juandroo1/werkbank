namespace Lines.Syntax;

/// <summary>An error in a line file, with the position where it was found.</summary>
public sealed class LineFileException : Exception
{
    public LineFileException(string message, int line, int column)
        : base($"{line}:{column}: {message}")
    {
        Line = line;
        Column = column;
    }

    public LineFileException()
    {
    }

    public LineFileException(string message)
        : base(message)
    {
    }

    public LineFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public int Line { get; }

    public int Column { get; }
}
