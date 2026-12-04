namespace Werkbank.Permissions.Tests;

public class CommandLineTests
{
    [Theory]
    [InlineData("dotnet test", new[] { "dotnet test" })]
    [InlineData("  dotnet   test\t--no-build ", new[] { "dotnet test --no-build" })]
    [InlineData("a; b && c || d | e & f\ng\r\nh", new[] { "a", "b", "c", "d", "e", "f", "g", "h" })]
    [InlineData("a;;b&&&c", new[] { "a", "b", "c" })]
    [InlineData("dotnet test 2>&1 | tail -n 20", new[] { "dotnet test 2>&1", "tail -n 20" })]
    [InlineData("make &> log.txt; cat log >&2", new[] { "make &> log.txt", "cat log >&2" })]
    [InlineData("a |& b", new[] { "a", "b" })]
    [InlineData("echo \"a;b && c\" ; ls", new[] { "echo \"a;b && c\"", "ls" })]
    [InlineData("echo 'x|y' | wc", new[] { "echo 'x|y'", "wc" })]
    [InlineData("echo a\\;b", new[] { "echo a\\;b" })]
    [InlineData("echo \"say \\\"hi; there\\\"\"", new[] { "echo \"say \\\"hi; there\\\"\"" })]
    public void Splits_into_sub_commands_respecting_quotes(string command, string[] expected)
    {
        Assert.Equal(expected, CommandLine.Split(command, respectQuotes: true, out var balanced));
        Assert.True(balanced);
    }

    [Fact]
    public void Without_quotes_every_separator_splits()
    {
        Assert.Equal(["echo \"a", "b\""], CommandLine.Split("echo \"a;b\"", respectQuotes: false, out _));
    }

    [Theory]
    [InlineData("echo \"open")]
    [InlineData("echo 'open")]
    public void An_open_quote_is_not_balanced(string command)
    {
        CommandLine.Split(command, respectQuotes: true, out var balanced);

        Assert.False(balanced);
    }

    [Theory]
    [InlineData("echo $(id)", true)]
    [InlineData("echo `id`", true)]
    [InlineData("diff <(ls a) <(ls b)", true)]
    [InlineData("tee >(gzip)", true)]
    [InlineData("echo $HOME > out.txt", false)]
    public void Finds_substitutions(string command, bool expected)
    {
        Assert.Equal(expected, CommandLine.HasSubstitution(command));
    }
}
