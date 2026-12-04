namespace Lines.Syntax;

public enum TokenKind
{
    Keyword,
    Word,
    Text,
    Number,
    LeftBracket,
    RightBracket,
    NewLine,
    End,
}

/// <summary>A token of a line file, with its position for error messages.</summary>
public sealed record Token(TokenKind Kind, string Value, int Line, int Column)
{
    public override string ToString() => Kind is TokenKind.NewLine or TokenKind.End ? Kind.ToString() : $"{Kind} '{Value}'";
}
