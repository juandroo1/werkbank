using Xunit;

namespace TextDiff.Tests;

public class ChangeNoteTests
{
    [Fact]
    public void No_changes()
    {
        Assert.Equal("Anna saved news.md without changes.\n", ChangeNote.For("news.md", "Hallo\n", "Hallo\n", "Anna"));
    }

    [Fact]
    public void One_changed_line()
    {
        Assert.Equal(
            "Anna changed news.md:\n\n--- news.md (before)\n+++ news.md (after)\n@@ -1,2 +1,2 @@\n Training\n-Dienstag\n+Mittwoch\n",
            ChangeNote.For("news.md", "Training\nDienstag\n", "Training\nMittwoch\n", "Anna"));
    }
}
