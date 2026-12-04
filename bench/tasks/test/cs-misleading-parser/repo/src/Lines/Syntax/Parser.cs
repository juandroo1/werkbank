using System.Globalization;

using Lines.Model;

namespace Lines.Syntax;

/// <summary>A stop as written in the file, before normalization.</summary>
public sealed record ParsedStop(string Name, int? Minute, int Line, int Column);

/// <summary>A line as written in the file, before normalization.</summary>
public sealed record ParsedLine(string Id, string Name, string Operator, Mode Mode, IReadOnlyList<ParsedStop> Stops);

/// <summary>
/// Reads the statements of a line file (see docs/FORMAT.md): <c>operator "…"</c> and <c>mode …</c> set the
/// values for the following lines; <c>line &lt;id&gt; "…"</c> starts a line, <c>stop &lt;name&gt; [minute]</c> adds
/// a stop and <c>end</c> closes the line.
/// </summary>
// TODO: stop names with parentheses come out wrong in the network report, e.g. "Bern (Kirchenfeld)".
// Probably the parser loses the part in parentheses somewhere in ParseStop; needs a look.
public sealed class Parser
{
    private readonly IReadOnlyList<Token> _tokens;
    private int _index;

    public Parser(IReadOnlyList<Token> tokens)
    {
        _tokens = tokens;
    }

    public static IReadOnlyList<ParsedLine> Parse(string text) => new Parser(new Lexer(text).Tokens()).ParseFile();

    public IReadOnlyList<ParsedLine> ParseFile()
    {
        var lines = new List<ParsedLine>();
        string? lineOperator = null;
        Mode? mode = null;
        while (true)
        {
            SkipNewLines();
            var token = Peek();
            if (token.Kind == TokenKind.End)
            {
                return lines;
            }

            if (IsKeyword(token, "operator"))
            {
                Next();
                lineOperator = Expect(TokenKind.Text, "operator name").Value;
                EndOfStatement();
            }
            else if (IsKeyword(token, "mode"))
            {
                Next();
                var word = Expect(TokenKind.Word, "mode");
                mode = word.Value switch
                {
                    "bus" => Mode.Bus,
                    "tram" => Mode.Tram,
                    "train" => Mode.Train,
                    _ => throw Error(word, $"unknown mode '{word.Value}'"),
                };
                EndOfStatement();
            }
            else if (IsKeyword(token, "line"))
            {
                lines.Add(ParseLine(
                    lineOperator ?? throw Error(token, "line before operator"),
                    mode ?? throw Error(token, "line before mode")));
            }
            else
            {
                throw Error(token, $"unexpected {token}");
            }
        }
    }

    private ParsedLine ParseLine(string lineOperator, Mode mode)
    {
        Next();
        var id = Peek().Kind is TokenKind.Number or TokenKind.Word ? Next() : throw Error(Peek(), "line id expected");
        var name = Expect(TokenKind.Text, "line name");
        EndOfStatement();
        var stops = new List<ParsedStop>();
        while (true)
        {
            SkipNewLines();
            var token = Peek();
            if (IsKeyword(token, "end"))
            {
                Next();
                EndOfStatement();
                break;
            }

            if (!IsKeyword(token, "stop"))
            {
                throw Error(token, $"expected stop or end, found {token}");
            }

            stops.Add(ParseStop());
        }

        if (stops.Count < 2)
        {
            throw Error(id, $"line {id.Value} needs at least two stops");
        }

        return new ParsedLine(id.Value, name.Value, lineOperator, mode, stops);
    }

    private ParsedStop ParseStop()
    {
        var keyword = Next();
        var name = Expect(TokenKind.Word, "stop name");
        int? minute = null;
        if (Peek().Kind == TokenKind.LeftBracket)
        {
            Next();
            var number = Expect(TokenKind.Number, "minute");
            minute = int.TryParse(number.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw Error(number, $"not a minute: '{number.Value}'");
            Expect(TokenKind.RightBracket, "']'");
        }

        EndOfStatement();
        return new ParsedStop(name.Value, minute, keyword.Line, keyword.Column);
    }

    private Token Peek() => _tokens[_index];

    private Token Next() => _tokens[_index++];

    private static bool IsKeyword(Token token, string keyword) => token.Kind == TokenKind.Keyword && token.Value == keyword;

    private Token Expect(TokenKind kind, string what)
    {
        var token = Peek();
        return token.Kind == kind ? Next() : throw Error(token, $"{what} expected, found {token}");
    }

    private void EndOfStatement()
    {
        var token = Peek();
        if (token.Kind == TokenKind.NewLine)
        {
            Next();
        }
        else if (token.Kind != TokenKind.End)
        {
            throw Error(token, $"end of line expected, found {token}");
        }
    }

    private void SkipNewLines()
    {
        while (Peek().Kind == TokenKind.NewLine)
        {
            Next();
        }
    }

    private static LineFileException Error(Token token, string message) => new(message, token.Line, token.Column);
}
