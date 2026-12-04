using Werkbank.Tools.Files;

namespace Werkbank.Tools.Tests.Files;

public class UnifiedDiffTests
{
    [Fact]
    public void A_change_shows_with_three_lines_of_context()
    {
        var diff = UnifiedDiff.Create("src/a.txt", "a\nb\nc\nd\ne\nf\ng\nh\n", "a\nb\nc\nD\ne\nf\ng\nh\n");

        Assert.Equal("--- a/src/a.txt\n+++ b/src/a.txt\n@@ -1,7 +1,7 @@\n a\n b\n c\n-d\n+D\n e\n f\n g\n", diff);
    }

    [Fact]
    public void Distant_changes_get_their_own_hunks()
    {
        var before = string.Concat(Enumerable.Range(1, 20).Select(index => $"l{index}\n"));
        var after = before.Replace("l2\n", "L2\n", StringComparison.Ordinal).Replace("l18\n", "L18\n", StringComparison.Ordinal);

        var diff = UnifiedDiff.Create("a.txt", before, after);

        Assert.Equal(
            "--- a/a.txt\n+++ b/a.txt\n"
            + "@@ -1,5 +1,5 @@\n l1\n-l2\n+L2\n l3\n l4\n l5\n"
            + "@@ -15,6 +15,6 @@\n l15\n l16\n l17\n-l18\n+L18\n l19\n l20\n",
            diff);
    }

    [Fact]
    public void Close_changes_share_a_hunk_and_insertions_count_right()
    {
        var diff = UnifiedDiff.Create("a.txt", "1\n2\n3\n4\n5\n", "1\nnew\n2\n3\n4\n5\nend\n");

        Assert.Equal("--- a/a.txt\n+++ b/a.txt\n@@ -1,5 +1,7 @@\n 1\n+new\n 2\n 3\n 4\n 5\n+end\n", diff);
    }

    [Fact]
    public void A_new_file_comes_from_dev_null()
    {
        Assert.Equal("--- /dev/null\n+++ b/new.txt\n@@ -0,0 +1,2 @@\n+x\n+y\n", UnifiedDiff.Create("new.txt", null, "x\ny\n"));
    }

    [Fact]
    public void A_missing_final_line_break_is_marked()
    {
        var diff = UnifiedDiff.Create("a.txt", "a\nb", "a\nb\n");

        Assert.Equal("--- a/a.txt\n+++ b/a.txt\n@@ -1,2 +1,2 @@\n a\n-b\n\\ No newline at end of file\n+b\n", diff);
    }

    [Fact]
    public void No_change_and_only_crlf_versus_lf_give_no_diff()
    {
        Assert.Equal("", UnifiedDiff.Create("a.txt", "a\nb\n", "a\nb\n"));
        Assert.Equal("", UnifiedDiff.Create("a.txt", "a\r\nb\r\n", "a\nb\n"));
    }
}
