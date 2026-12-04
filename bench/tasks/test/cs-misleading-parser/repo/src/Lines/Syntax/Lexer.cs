using System.Text;

namespace Lines.Syntax;

/// <summary>
/// Splits a line file into tokens. Keywords are <c>line</c>, <c>stop</c>, <c>end</c>, <c>operator</c> and
/// <c>mode</c>. A <c>#</c> starts a comment up to the end of the line, except inside quotes. Stop names after
/// <c>stop</c> run to the end of the line, to a <c>[</c> or to a comment.
/// </summary>
public sealed class Lexer
{
    private static readonly HashSet<string> Keywords = ["line", "stop", "end", "operator", "mode"];

    private readonly string _text;
    private int _position;
    private int _line = 1;
    private int _column = 1;

    public Lexer(string text)
    {
        _text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    public IReadOnlyList<Token> Tokens()
    {
        var tokens = new List<Token>();
        var afterStop = false;
        while (_position < _text.Length)
        {
            var c = _text[_position];
            if (c == '\n')
            {
                tokens.Add(new Token(TokenKind.NewLine, "\n", _line, _column));
                Advance();
                afterStop = false;
            }
            else if (c is ' ' or '\t')
            {
                Advance();
            }
            else if (c == '#')
            {
                SkipComment();
            }
            else if (c == '[')
            {
                tokens.Add(new Token(TokenKind.LeftBracket, "[", _line, _column));
                Advance();
                afterStop = false;
            }
            else if (c == ']')
            {
                tokens.Add(new Token(TokenKind.RightBracket, "]", _line, _column));
                Advance();
            }
            else if (c == '"')
            {
                tokens.Add(ReadText());
            }
            else if (afterStop)
            {
                tokens.Add(ReadStopName());
                afterStop = false;
            }
            else if (char.IsDigit(c))
            {
                tokens.Add(ReadWhile(TokenKind.Number, ch => char.IsLetterOrDigit(ch)));
            }
            else
            {
                var word = ReadWhile(TokenKind.Word, ch => !char.IsWhiteSpace(ch) && ch is not '[' and not ']' and not '#' and not '"');
                if (Keywords.Contains(word.Value))
                {
                    word = word with { Kind = TokenKind.Keyword };
                    afterStop = word.Value == "stop";
                }

                tokens.Add(word);
            }
        }

        tokens.Add(new Token(TokenKind.End, "", _line, _column));
        return tokens;
    }

    private void Advance()
    {
        if (_text[_position] == '\n')
        {
            _line++;
            _column = 1;
        }
        else
        {
            _column++;
        }

        _position++;
    }

    private void SkipComment()
    {
        while (_position < _text.Length && _text[_position] != '\n')
        {
            Advance();
        }
    }

    private Token ReadText()
    {
        var (line, column) = (_line, _column);
        Advance();
        var value = new StringBuilder();
        while (_position < _text.Length && _text[_position] != '"')
        {
            if (_text[_position] == '\n')
            {
                throw new LineFileException("unterminated text", line, column);
            }

            value.Append(_text[_position]);
            Advance();
        }

        if (_position >= _text.Length)
        {
            throw new LineFileException("unterminated text", line, column);
        }

        Advance();
        return new Token(TokenKind.Text, value.ToString(), line, column);
    }

    private Token ReadStopName()
    {
        var (line, column) = (_line, _column);
        var value = new StringBuilder();
        while (_position < _text.Length && _text[_position] is not '\n' and not '#' and not '[')
        {
            value.Append(_text[_position]);
            Advance();
        }

        return new Token(TokenKind.Word, value.ToString().TrimEnd(), line, column);
    }

    private Token ReadWhile(TokenKind kind, Func<char, bool> accept)
    {
        var (line, column) = (_line, _column);
        var start = _position;
        while (_position < _text.Length && accept(_text[_position]))
        {
            Advance();
        }

        return new Token(kind, _text[start.._position], line, column);
    }
}
