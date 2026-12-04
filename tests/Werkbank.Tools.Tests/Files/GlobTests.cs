using Werkbank.Tools.Files;

namespace Werkbank.Tools.Tests.Files;

public class GlobTests
{
    [Theory]
    [InlineData("*.cs", "a.cs", true)]
    [InlineData("*.cs", "src/a.cs", false)]
    [InlineData("**/*.cs", "a.cs", true)]
    [InlineData("**/*.cs", "src/deep/a.cs", true)]
    [InlineData("src/**", "src/a/b.txt", true)]
    [InlineData("src/**", "other/a.txt", false)]
    [InlineData("src/**/test.py", "src/test.py", true)]
    [InlineData("src/**/test.py", "src/a/b/test.py", true)]
    [InlineData("a?.txt", "ab.txt", true)]
    [InlineData("a?.txt", "a/.txt", false)]
    [InlineData("[ab].txt", "b.txt", true)]
    [InlineData("[!ab].txt", "b.txt", false)]
    [InlineData("[!ab].txt", "c.txt", true)]
    [InlineData("[a-c].txt", "b.txt", true)]
    [InlineData("[-x].txt", "-.txt", true)]
    [InlineData("**.cs", "src/a.cs", false)]
    [InlineData(@"\*.txt", "*.txt", true)]
    [InlineData(@"\*.txt", "a.txt", false)]
    [InlineData("[ab", "[ab", true)]
    [InlineData("a.(b)+", "a.(b)+", true)]
    public void Matches_like_git(string pattern, string path, bool expected)
    {
        Assert.Equal(expected, Glob.Parse(pattern).IsMatch(path));
    }

    [Fact]
    public void A_class_never_matches_the_separator()
    {
        Assert.False(Glob.Parse("a[!x]b").IsMatch("a/b"));
    }

    [Fact]
    public void Case_follows_the_platform()
    {
        Assert.Equal(OperatingSystem.IsWindows(), Glob.Parse("*.CS").IsMatch("a.cs"));
    }
}
