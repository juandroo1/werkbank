using Werkbank.Tools.Files;

namespace Werkbank.Tools.Tests.Files;

/// <summary>Cases from the gitignore documentation (https://git-scm.com/docs/gitignore).</summary>
public class GitIgnoreTests
{
    [Theory]
    [InlineData("*.log", "debug.log", false, true)]
    [InlineData("*.log", "logs/debug.log", false, true)]
    [InlineData("/debug.log", "debug.log", false, true)]
    [InlineData("/debug.log", "logs/debug.log", false, false)]
    [InlineData("doc/frotz", "doc/frotz", true, true)]
    [InlineData("doc/frotz", "a/doc/frotz", true, false)]
    [InlineData("frotz/", "frotz", true, true)]
    [InlineData("frotz/", "a/frotz", true, true)]
    [InlineData("frotz/", "frotz", false, false)]
    [InlineData("bin", "src/bin", true, true)]
    [InlineData("**/foo", "a/b/foo", false, true)]
    [InlineData("abc/**", "abc/x/y", false, true)]
    [InlineData("a/**/b", "a/b", false, true)]
    [InlineData("a/**/b", "a/x/y/b", false, true)]
    [InlineData("# comment", "# comment", false, false)]
    [InlineData(@"\#file", "#file", false, true)]
    [InlineData("name   ", "name", false, true)]
    public void Matches_like_git(string pattern, string path, bool isDirectory, bool ignored)
    {
        Assert.Equal(ignored, GitIgnore.IsIgnored([GitIgnore.Parse("", pattern)], path, isDirectory));
    }

    [Fact]
    public void The_last_matching_pattern_wins_and_negation_reincludes()
    {
        var file = GitIgnore.Parse("", "*.log\n!keep.log\n");

        Assert.True(GitIgnore.IsIgnored([file], "a.log", false));
        Assert.False(GitIgnore.IsIgnored([file], "keep.log", false));
    }

    [Fact]
    public void A_nested_file_applies_below_its_directory_and_overrides_the_root()
    {
        var root = GitIgnore.Parse("", "*.tmp\n");
        var nested = GitIgnore.Parse("src", "!keep.tmp\n/local.txt\n");

        Assert.True(GitIgnore.IsIgnored([root, nested], "src/a.tmp", false));
        Assert.False(GitIgnore.IsIgnored([root, nested], "src/keep.tmp", false));
        Assert.True(GitIgnore.IsIgnored([root, nested], "src/local.txt", false));
        Assert.False(GitIgnore.IsIgnored([root, nested], "local.txt", false));
        Assert.False(GitIgnore.IsIgnored([root, nested], "src/deep/local.txt", false));
    }

    [Fact]
    public void Crlf_line_endings_are_handled()
    {
        Assert.True(GitIgnore.IsIgnored([GitIgnore.Parse("", "a.txt\r\nb.txt\r\n")], "b.txt", false));
    }
}
