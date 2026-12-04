using System.Text;

using Werkbank.Core.Agent;
using Werkbank.Tools.Files;
using Werkbank.Tools.Tests.Paths;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

public sealed class EditFileToolTests : IDisposable
{
    private readonly TestWorkspace workspace = new();
    private readonly ReadTracker tracker = new();
    private readonly RecordingObserver observer = new();

    private EditFileTool Tool => new(workspace.Guard, tracker, observer);

    public void Dispose() => workspace.Dispose();

    [Fact]
    public async Task Replaces_the_text_and_returns_a_diff()
    {
        var full = workspace.Write("src/a.cs", "class A\n{\n    int x = 1;\n}\n");
        await Read("src/a.cs");

        var result = await Edit("src/a.cs", "int x = 1;", "int x = 2;");

        Assert.False(result.IsError);
        Assert.Equal(
            "Replaced 1 occurrence in \"src/a.cs\".\n--- a/src/a.cs\n+++ b/src/a.cs\n@@ -1,4 +1,4 @@\n class A\n {\n-    int x = 1;\n+    int x = 2;\n }",
            result.Content);
        Assert.Equal("class A\n{\n    int x = 2;\n}\n", File.ReadAllText(full));
        var change = Assert.Single(observer.Changes);
        Assert.Equal("src/a.cs", change.Path);
        Assert.False(change.Created);
        Assert.Contains("+    int x = 2;", change.Diff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replace_all_changes_every_occurrence()
    {
        var full = workspace.Write("a.txt", "foo bar foo\nfoo\n");
        await Read("a.txt");

        var result = await Edit("a.txt", "foo", "baz", replaceAll: true);

        Assert.StartsWith("Replaced 3 occurrences in \"a.txt\".", result.Content, StringComparison.Ordinal);
        Assert.Equal("baz bar baz\nbaz\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task An_empty_new_text_deletes()
    {
        var full = workspace.Write("a.txt", "keep\ndrop\nkeep\n");
        await Read("a.txt");

        await Edit("a.txt", "drop\n", "");

        Assert.Equal("keep\nkeep\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task A_crlf_file_stays_crlf()
    {
        var full = workspace.Write("a.cs", "line 1\r\nline 2\r\nline 3\r\n");
        await Read("a.cs");

        await Edit("a.cs", "line 1\nline 2\n", "line 1\nnew\nline 2\n");

        Assert.Equal("line 1\r\nnew\r\nline 2\r\nline 3\r\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task Mixed_line_endings_only_change_where_the_text_is_replaced()
    {
        var full = workspace.Write("mixed.txt", "a\r\nb\nc\r\nd\n");
        await Read("mixed.txt");

        await Edit("mixed.txt", "b\nc", "B\nC");

        Assert.Equal("a\r\nB\nC\r\nd\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task The_byte_order_mark_and_utf16_are_kept()
    {
        var bom = workspace.WriteBytes("bom.txt", [.. Encoding.UTF8.GetPreamble(), .. "alt\n"u8]);
        var utf16 = workspace.WriteBytes("u16.txt", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("alt\n")]);
        await Read("bom.txt");
        await Read("u16.txt");

        await Edit("bom.txt", "alt", "neu");
        await Edit("u16.txt", "alt", "neu");

        Assert.Equal([.. Encoding.UTF8.GetPreamble(), .. "neu\n"u8], File.ReadAllBytes(bom));
        Assert.Equal([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("neu\n")], File.ReadAllBytes(utf16));
    }

    [Fact]
    public async Task A_file_written_by_werkbank_can_be_edited_again_without_reading()
    {
        var full = workspace.Write("a.txt", "eins\n");
        await Read("a.txt");

        await Edit("a.txt", "eins", "zwei");
        var second = await Edit("a.txt", "zwei", "drei");

        Assert.False(second.IsError);
        Assert.Equal("drei\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task Reading_a_range_is_enough()
    {
        var full = workspace.Write("a.txt", string.Concat(Enumerable.Range(1, 100).Select(index => $"line {index}\n")));
        await Read("a.txt", startLine: 50, endLine: 51);

        var result = await Edit("a.txt", "line 99\n", "line 99!\n");

        Assert.False(result.IsError);
        Assert.Contains("line 99!\n", File.ReadAllText(full), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_was_not_read_is_refused()
    {
        var full = workspace.Write("a.txt", "x\n");

        var result = await Edit("a.txt", "x", "y");

        AssertError("\"a.txt\" has not been read in this session. Read it with read_file before editing it.", result);
        Assert.Equal("x\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task A_file_changed_since_reading_must_be_read_again()
    {
        var full = workspace.Write("a.txt", "x\n");
        await Read("a.txt");
        File.WriteAllText(full, "x changed by run_command\n");

        var refused = await Edit("a.txt", "x", "y");
        await Read("a.txt");
        var accepted = await Edit("a.txt", "changed", "kept");

        AssertError("\"a.txt\" has changed since it was last read (for example by run_command). Read it again before changing it.", refused);
        Assert.False(accepted.IsError);
        Assert.Equal("x kept by run_command\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task Old_text_must_occur()
    {
        workspace.Write("a.txt", "  indented\n");
        await Read("a.txt");

        var result = await Edit("a.txt", "indented\n  ", "x");

        AssertError(
            "old_text was not found in \"a.txt\". It must match the file exactly, including whitespace and indentation, without line numbers. Read the file again if unsure.",
            result);
    }

    [Fact]
    public async Task Old_text_must_be_unique_without_replace_all()
    {
        var full = workspace.Write("a.txt", "x\nx\n");
        await Read("a.txt");

        var result = await Edit("a.txt", "x", "y");

        AssertError(
            "old_text occurs 2 times in \"a.txt\". Include more surrounding lines to make it unique, or set replace_all to true to replace every occurrence.",
            result);
        Assert.Equal("x\nx\n", File.ReadAllText(full));
    }

    [Theory]
    [InlineData("", "y", "old_text must not be empty. Use write_file to create a new file.")]
    [InlineData("x", "x", "old_text and new_text are identical; nothing to change.")]
    [InlineData("x\r\n", "x\n", "old_text and new_text are identical; nothing to change.")]
    public async Task Pointless_edits_are_refused(string oldText, string newText, string expected)
    {
        workspace.Write("a.txt", "x\n");
        await Read("a.txt");

        AssertError(expected, await Edit("a.txt", oldText, newText));
    }

    [Fact]
    public async Task Invalid_utf8_is_refused_and_the_file_stays_as_it_is()
    {
        byte[] bytes = [.. "abc "u8, 0xC3, 0x28, .. "\n"u8];
        var full = workspace.WriteBytes("latin.txt", bytes);
        await Read("latin.txt");

        var result = await Edit("latin.txt", "abc", "xyz");

        AssertError("\"latin.txt\" is not valid UTF-8 text; it cannot be changed without damaging it.", result);
        Assert.Equal(bytes, File.ReadAllBytes(full));
    }

    [Fact]
    public async Task Errors_of_the_path_guard_go_back_unchanged()
    {
        workspace.Write(".git/config", "[core]\n");
        workspace.Write("src/a.cs", "x");
        File.WriteAllText(Path.Join(workspace.Outside, "secret.txt"), "x");
        Links.Directory(Path.Join(workspace.Root, "out"), workspace.Outside);
        await Read(".git/config");

        AssertError("Access denied: \".git/config\" is inside .git/ or .werkbank/, which no tool may change.", await Edit(".git/config", "core", "x"));
        AssertError("Access denied: \"out/secret.txt\" goes through a link that points outside the workspace.", await Edit("out/secret.txt", "x", "y"));
        AssertError("Access denied: \"../secret.txt\" is outside the workspace.", await Edit("../secret.txt", "x", "y"));
        AssertError("Invalid path \"src\": it is a directory, not a file.", await Edit("src", "x", "y"));
    }

    [Theory]
    [InlineData("missing.txt")]
    [InlineData("no/dir/missing.txt")]
    public async Task A_missing_file_points_to_write_file(string path)
    {
        AssertError($"File not found: \"{path}\". Use write_file to create a new file.", await Edit(path, "x", "y"));
    }

    [Fact]
    public void Streams_its_input()
    {
        Assert.True(Tool.Definition.EagerInputStreaming);
    }

    private async Task Read(string path, int startLine = 1, int? endLine = null)
    {
        var input = endLine is null ? Input(new { path, start_line = startLine }) : Input(new { path, start_line = startLine, end_line = endLine });
        Assert.False((await new ReadFileTool(workspace.Guard, tracker).ExecuteAsync(input, Token)).IsError);
    }

    private Task<ToolOutcome> Edit(string path, string oldText, string newText, bool replaceAll = false) =>
        Tool.ExecuteAsync(Input(new { path, old_text = oldText, new_text = newText, replace_all = replaceAll }), Token);

    private static void AssertError(string expected, ToolOutcome result)
    {
        Assert.True(result.IsError, result.Content);
        Assert.Equal(expected, result.Content);
    }
}

internal sealed class RecordingObserver : IFileChangeObserver
{
    public List<FileChange> Changes { get; } = [];

    public void FileChanged(FileChange change) => Changes.Add(change);
}
