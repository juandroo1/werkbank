using Werkbank.Core.Configuration;

namespace Werkbank.Core.Tests.Configuration;

public class EnvFileTests
{
    [Fact]
    public void Reads_keys_and_values_and_skips_comments()
    {
        var values = EnvFile.Parse("# comment\nA=1\n\n  B = two words  \n# C=3\n");

        Assert.Equal(2, values.Count);
        Assert.Equal("1", values["A"]);
        Assert.Equal("two words", values["B"]);
    }

    [Fact]
    public void Removes_surrounding_quotes_and_keeps_equals_signs_in_values()
    {
        var values = EnvFile.Parse("A=\"quoted\"\nB='single'\nC=x=y\n");

        Assert.Equal("quoted", values["A"]);
        Assert.Equal("single", values["B"]);
        Assert.Equal("x=y", values["C"]);
    }

    [Fact]
    public void Handles_crlf_and_ignores_lines_without_key()
    {
        var values = EnvFile.Parse("A=1\r\n=nokey\r\nnoequals\r\nB=\r\n");

        Assert.Equal(["A", "B"], values.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("", values["B"]);
    }
}
