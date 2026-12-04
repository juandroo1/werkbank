using System.Text;

using Werkbank.Core.Agent;
using Werkbank.Tools.Files;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

public sealed class WriteFileToolTests : IDisposable
{
    private readonly TestWorkspace workspace = new();
    private readonly ReadTracker tracker = new();
    private readonly RecordingObserver observer = new();

    private WriteFileTool Tool => new(workspace.Guard, tracker, observer);

    public void Dispose() => workspace.Dispose();

    [Fact]
    public async Task Creates_a_new_file_with_its_directories()
    {
        var result = await Write("src/new/b.cs", "class B\n{\n}\n");

        Assert.False(result.IsError);
        Assert.Equal("Created \"src/new/b.cs\" (3 lines).", result.Content);
        Assert.Equal("class B\n{\n}\n"u8.ToArray(), File.ReadAllBytes(Path.Join(workspace.Root, "src", "new", "b.cs")));
        var change = Assert.Single(observer.Changes);
        Assert.True(change.Created);
        Assert.Equal("--- /dev/null\n+++ b/src/new/b.cs\n@@ -0,0 +1,3 @@\n+class B\n+{\n+}\n", change.Diff);
    }

    [Fact]
    public async Task A_created_file_can_be_edited_and_replaced_without_reading()
    {
        await Write("a.txt", "eins\n");

        var edited = await new EditFileTool(workspace.Guard, tracker).ExecuteAsync(Input(new { path = "a.txt", old_text = "eins", new_text = "zwei" }), Token);
        var replaced = await Write("a.txt", "drei\n");

        Assert.False(edited.IsError);
        Assert.Equal("Replaced the content of \"a.txt\" (1 lines).", replaced.Content);
        Assert.Equal("drei\n", File.ReadAllText(Path.Join(workspace.Root, "a.txt")));
    }

    [Fact]
    public async Task A_replaced_file_keeps_crlf_and_its_byte_order_mark()
    {
        var full = workspace.WriteBytes("a.cs", [.. Encoding.UTF8.GetPreamble(), .. "alt\r\nalt\r\n"u8]);
        await Read("a.cs");

        var result = await Write("a.cs", "neu\nneu\nneu\n");

        Assert.Equal("Replaced the content of \"a.cs\" (3 lines).", result.Content);
        Assert.Equal([.. Encoding.UTF8.GetPreamble(), .. "neu\r\nneu\r\nneu\r\n"u8], File.ReadAllBytes(full));
        Assert.Equal("--- a/a.cs\n+++ b/a.cs\n@@ -1,2 +1,3 @@\n-alt\n-alt\n+neu\n+neu\n+neu\n", observer.Changes[^1].Diff);
    }

    [Fact]
    public async Task A_replaced_lf_file_stays_lf()
    {
        var full = workspace.Write("a.sh", "echo alt\n");
        await Read("a.sh");

        await Write("a.sh", "echo neu\r\n");

        Assert.Equal("echo neu\n", File.ReadAllText(full));
    }

    [Fact]
    public async Task An_existing_file_that_was_not_read_is_refused()
    {
        var full = workspace.Write("a.txt", "wichtig\n");

        var result = await Write("a.txt", "weg\n");

        AssertError("\"a.txt\" already exists and has not been read in this session. Read it with read_file before replacing it, or use edit_file.", result);
        Assert.Equal("wichtig\n", File.ReadAllText(full));
        Assert.Empty(observer.Changes);
    }

    [Fact]
    public async Task An_existing_file_changed_since_reading_is_refused()
    {
        var full = workspace.Write("a.txt", "x\n");
        await Read("a.txt");
        File.WriteAllText(full, "y\n");

        var result = await Write("a.txt", "z\n");

        AssertError("\"a.txt\" has changed since it was last read (for example by run_command). Read it again before changing it.", result);
        Assert.Equal("y\n", File.ReadAllText(full));
    }

    [Theory]
    [InlineData(".werkbank/settings.json", "Access denied: \".werkbank/settings.json\" is inside .git/ or .werkbank/, which no tool may change.")]
    [InlineData(".GIT/hooks/pre-commit", "Access denied: \".GIT/hooks/pre-commit\" is inside .git/ or .werkbank/, which no tool may change.")]
    [InlineData("src/.git/config", "Access denied: \"src/.git/config\" is inside .git/ or .werkbank/, which no tool may change.")]
    [InlineData("/etc/cron.d/x", "Access denied: \"/etc/cron.d/x\" is outside the workspace.")]
    [InlineData("src", "Invalid path \"src\": it is a directory, not a file.")]
    public async Task Protected_and_invalid_paths_are_refused(string path, string expected)
    {
        Directory.CreateDirectory(Path.Join(workspace.Root, "src"));

        AssertError(expected, await Write(path, "x"));
        Assert.False(Directory.Exists(Path.Join(workspace.Root, ".werkbank")));
        Assert.False(Directory.Exists(Path.Join(workspace.Root, ".git")));
    }

    [Fact]
    public void Streams_its_input()
    {
        Assert.True(Tool.Definition.EagerInputStreaming);
    }

    private async Task Read(string path) =>
        Assert.False((await new ReadFileTool(workspace.Guard, tracker).ExecuteAsync(Input(new { path }), Token)).IsError);

    private Task<ToolOutcome> Write(string path, string content) => Tool.ExecuteAsync(Input(new { path, content }), Token);

    private static void AssertError(string expected, ToolOutcome result)
    {
        Assert.True(result.IsError, result.Content);
        Assert.Equal(expected, result.Content);
    }
}
