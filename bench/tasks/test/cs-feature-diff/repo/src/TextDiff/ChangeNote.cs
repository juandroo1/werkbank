namespace TextDiff;

/// <summary>Change notes for edited pages of the club website, sent to the web team by mail.</summary>
public static class ChangeNote
{
    public static string For(string page, string before, string after, string editor)
    {
        var diff = Differ.Unified(before, after, $"{page} (before)", $"{page} (after)");
        return diff.Length == 0
            ? $"{editor} saved {page} without changes.\n"
            : $"{editor} changed {page}:\n\n{diff}";
    }
}
