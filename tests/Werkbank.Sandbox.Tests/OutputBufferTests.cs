namespace Werkbank.Sandbox.Tests;

public class OutputBufferTests
{
    [Fact]
    public void Short_output_stays_whole()
    {
        var buffer = new OutputBuffer(5, 5);
        buffer.Append("abc");
        buffer.Append("defghij");

        Assert.Equal("abcdefghij", buffer.ToString());
        Assert.Equal(10, buffer.Total);
    }

    [Fact]
    public void Long_output_keeps_beginning_and_end()
    {
        var buffer = new OutputBuffer(5, 5);
        foreach (var chunk in new[] { "01234", "56789", "abcde", "fghij" })
        {
            buffer.Append(chunk);
        }

        Assert.Equal("01234\n[... 10 characters cut ...]\nfghij", buffer.ToString());
    }

    [Fact]
    public void One_character_over_the_limit_is_cut()
    {
        var buffer = new OutputBuffer(3, 3);
        buffer.Append("abcdefg");

        Assert.Equal("abc\n[... 1 characters cut ...]\nefg", buffer.ToString());
    }

    [Fact]
    public void A_flood_does_not_grow_the_buffer()
    {
        var buffer = new OutputBuffer();
        var line = new string('x', 8191) + "\n";
        for (var index = 0; index < 10_000; index++)
        {
            buffer.Append(line);
        }

        var text = buffer.ToString();
        Assert.True(text.Length < 30_100, $"{text.Length}");
        Assert.Contains("[... 81890000 characters cut ...]", text, StringComparison.Ordinal);
    }
}
