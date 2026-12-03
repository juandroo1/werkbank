namespace Werkbank.Architecture.Tests;

/// <summary>Secrets and build output never reach the (public) repository; bench results do.</summary>
public class GitIgnoreTests
{
    private static readonly string[] Lines = [.. Repository.ReadText(".gitignore").Split('\n').Select(line => line.Trim())];

    [Theory]
    [InlineData(".env")]
    [InlineData(".claude/settings.local.json")]
    [InlineData("[Bb]in/")]
    [InlineData("[Oo]bj/")]
    [InlineData("bench/work/")]
    public void Ignores(string pattern)
    {
        Assert.Contains(pattern, Lines);
    }

    [Fact]
    public void Keeps_env_example_and_bench_results()
    {
        Assert.DoesNotContain(Lines, line => line is ".env*" or "*.example" or ".env.*");
        Assert.DoesNotContain(Lines, line => line.StartsWith("bench/results", StringComparison.Ordinal));
    }

    [Fact]
    public void Line_endings_are_normalized_to_lf()
    {
        var attributes = Repository.ReadText(".gitattributes").Split('\n');

        Assert.Contains("* text=auto eol=lf", attributes);
    }
}
