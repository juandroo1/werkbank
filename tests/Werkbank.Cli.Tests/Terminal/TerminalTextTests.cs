using Werkbank.Cli.Terminal;

namespace Werkbank.Cli.Tests.Terminal;

public sealed class TerminalTextTests
{
    [Theory]
    [InlineData("a\e]52;c;SGVsbG8=\ab", "a␛]52;c;SGVsbG8=␇b")] // OSC 52 writes the clipboard
    [InlineData("\e]0;pwned\x07", "␛]0;pwned␇")] // window title
    [InlineData("\e[31mred\e[0m", "␛[31mred␛[0m")] // colours
    [InlineData("\e[2J\e[1;1H", "␛[2J␛[1;1H")] // clear screen, move cursor
    [InlineData("x\x9b" + "31m", "x<U+009B>31m")] // C1 CSI
    [InlineData("x\x9d" + "0;t", "x<U+009D>0;t")] // C1 OSC
    [InlineData("abc\x202e" + "fed", "abc<U+202E>fed")] // bidi override
    [InlineData("a\x200b" + "b", "a<U+200B>b")] // zero width space
    [InlineData("line\roverwrite", "lineoverwrite")] // carriage return
    [InlineData("crlf\r\nnext", "crlf\nnext")]
    [InlineData("a\bb", "a␈b")] // backspace
    [InlineData("nul\0", "nul␀")]
    [InlineData("del\x7f", "del␡")]
    public void Control_sequences_become_visible_text(string input, string expected)
    {
        Assert.Equal(expected, TerminalText.Clean(input));
    }

    [Theory]
    [InlineData("a\tb\nc")]
    [InlineData("[bold red]Allow?[/] ä ö ü — ✓")]
    [InlineData("")]
    public void Normal_text_stays_as_it_is(string input)
    {
        Assert.Same(input, TerminalText.Clean(input));
    }

    [Fact]
    public void Null_becomes_empty()
    {
        Assert.Equal("", TerminalText.Clean(null));
    }

    [Fact]
    public void A_sequence_split_across_two_deltas_is_caught_as_well()
    {
        const string Whole = "ok\e]52;c;c2VjcmV0\a done";
        for (var cut = 0; cut <= Whole.Length; cut++)
        {
            var parts = TerminalText.Clean(Whole[..cut]) + TerminalText.Clean(Whole[cut..]);

            Assert.Equal(TerminalText.Clean(Whole), parts);
            Assert.DoesNotContain('\e', parts);
        }
    }

    [Fact]
    public void No_control_character_survives()
    {
        var all = new string([.. Enumerable.Range(0, 0x3000).Select(code => (char)code)]);

        var clean = TerminalText.Clean(all);

        Assert.DoesNotContain(clean, character =>
            (char.IsControl(character) && character is not ('\n' or '\t'))
            || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format);
    }
}
