using Lines.Model;
using Lines.Syntax;
using Xunit;

namespace Lines.Tests;

public class SyntaxTests
{
    private const string File = """
        # test file
        operator "Bernmobil"
        mode tram

        line 9 "Wabern – Wankdorf"
          stop Wabern, Gurtenbahn (Kante A) [0]  # barrier-free
          stop Bern (Weissenbühl) [3]
          stop Bern, Bhf
        end

        mode bus
        line N11 "Night"
          stop Köniz, Zentrum [0]
          stop Bern, Bahnhof [12]
        end
        """;

    [Fact]
    public void Lexer_reads_stop_names_to_the_bracket()
    {
        var tokens = new Lexer("stop Bern (Weissenbühl) [3] # x\n").Tokens();
        Assert.Equal(
            [TokenKind.Keyword, TokenKind.Word, TokenKind.LeftBracket, TokenKind.Number, TokenKind.RightBracket, TokenKind.NewLine, TokenKind.End],
            tokens.Select(token => token.Kind));
        Assert.Equal("Bern (Weissenbühl)", tokens[1].Value);
    }

    [Fact]
    public void Lexer_rejects_unterminated_text()
    {
        var error = Assert.Throws<LineFileException>(() => new Lexer("operator \"Bern\nline").Tokens());
        Assert.Equal((1, 10), (error.Line, error.Column));
    }

    [Fact]
    public void Parser_reads_lines_with_operator_and_mode()
    {
        var lines = Parser.Parse(File);
        Assert.Equal(2, lines.Count);
        Assert.Equal(("9", "Wabern – Wankdorf", "Bernmobil", Mode.Tram), (lines[0].Id, lines[0].Name, lines[0].Operator, lines[0].Mode));
        Assert.Equal(["Wabern, Gurtenbahn (Kante A)", "Bern (Weissenbühl)", "Bern, Bhf"], lines[0].Stops.Select(stop => stop.Name));
        Assert.Equal([0, 3, null], lines[0].Stops.Select(stop => stop.Minute));
        Assert.Equal(("N11", Mode.Bus), (lines[1].Id, lines[1].Mode));
    }

    [Theory]
    [InlineData("line 1 \"x\"\n stop A\n stop B\nend\n", "1:1: line before operator")]
    [InlineData("operator \"o\"\nmode boat\n", "2:6: unknown mode 'boat'")]
    [InlineData("operator \"o\"\nmode bus\nline 1 \"x\"\n stop A\nend\n", "3:6: line 1 needs at least two stops")]
    [InlineData("operator \"o\"\nmode bus\nline 1 \"x\"\n stop A\n stop B\n", "6:1: expected stop or end, found End")]
    [InlineData("operator \"o\"\nmode bus\nline 1 \"x\"\n stop A [x]\n", "4:10: minute expected, found Word 'x'")]
    public void Parser_errors(string text, string message)
    {
        Assert.Equal(message, Assert.Throws<LineFileException>(() => Parser.Parse(text)).Message);
    }
}
