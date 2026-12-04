using System.Security.Cryptography;
using System.Text;

using Werkbank.Tools.Files;
using Werkbank.Tools.Tests.Paths;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

public sealed class ReadFileToolTests : IDisposable
{
    private readonly TestWorkspace workspace = new();
    private readonly ReadTracker tracker = new();

    private ReadFileTool Tool => new(workspace.Guard, tracker);

    public void Dispose() => workspace.Dispose();

    [Fact]
    public async Task Reads_the_whole_file_with_line_numbers()
    {
        workspace.Write("src/a.cs", "class A\n{\n}\n");

        var result = await Tool.ExecuteAsync(Input(new { path = "src/a.cs" }), Token);

        Assert.False(result.IsError);
        Assert.Equal("1\tclass A\n2\t{\n3\t}", result.Content);
    }

    [Fact]
    public async Task Numbers_are_right_aligned_and_crlf_and_the_bom_are_not_shown()
    {
        var lines = string.Join("\r\n", Enumerable.Range(1, 10).Select(index => $"line {index}"));
        workspace.WriteBytes("a.txt", [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(lines)]);

        var result = await Tool.ExecuteAsync(Input(new { path = "a.txt", start_line = 8 }), Token);

        Assert.Equal(" 8\tline 8\n 9\tline 9\n10\tline 10\n[Lines 8-10 of 10 shown. Use start_line and end_line to read more.]", result.Content);
    }

    [Fact]
    public async Task Reads_a_range_and_says_what_is_left_out()
    {
        workspace.Write("a.txt", string.Join("\n", Enumerable.Range(1, 50).Select(index => $"l{index}")));

        var result = await Tool.ExecuteAsync(Input(new { path = "a.txt", start_line = 10, end_line = 12 }), Token);

        Assert.Equal("10\tl10\n11\tl11\n12\tl12\n[Lines 10-12 of 50 shown. Use start_line and end_line to read more.]", result.Content);
    }

    [Fact]
    public async Task An_end_beyond_the_file_is_clamped()
    {
        workspace.Write("a.txt", "x\ny\n");

        var result = await Tool.ExecuteAsync(Input(new { path = "a.txt", start_line = 2, end_line = 99 }), Token);

        Assert.Equal("2\ty\n[Lines 2-2 of 2 shown. Use start_line and end_line to read more.]", result.Content);
    }

    [Fact]
    public async Task Stops_after_2000_lines()
    {
        workspace.Write("big.txt", string.Join("\n", Enumerable.Range(1, 2500)));

        var result = await Tool.ExecuteAsync(Input(new { path = "big.txt" }), Token);

        var lines = result.Content.Split('\n');
        Assert.Equal(2001, lines.Length);
        Assert.Equal("   1\t1", lines[0]);
        Assert.Equal("2000\t2000", lines[1999]);
        Assert.Equal("[Lines 1-2000 of 2500 shown. Use start_line and end_line to read more.]", lines[2000]);
    }

    [Fact]
    public async Task Stops_at_the_character_limit()
    {
        workspace.Write("wide.txt", string.Join("\n", Enumerable.Range(1, 100).Select(_ => new string('x', 1500))));

        var result = await Tool.ExecuteAsync(Input(new { path = "wide.txt" }), Token);

        var lines = result.Content.Split('\n');
        Assert.Equal(67, lines.Length);
        Assert.Equal("[Stopped after 99000 characters at line 66 of 100. Use start_line to continue.]", lines[^1]);
    }

    [Fact]
    public async Task Cuts_long_lines()
    {
        workspace.Write("min.js", new string('a', 5000));

        var result = await Tool.ExecuteAsync(Input(new { path = "min.js" }), Token);

        Assert.Equal($"1\t{new string('a', 2000)} [... line cut at 2000 of 5000 characters]", result.Content);
    }

    [Fact]
    public async Task An_empty_file_says_so()
    {
        workspace.Write("empty.txt", "");

        var result = await Tool.ExecuteAsync(Input(new { path = "empty.txt" }), Token);

        Assert.Equal("(empty file)", result.Content);
        Assert.False(result.IsError);
    }

    [Fact]
    public async Task Records_the_hash_of_the_whole_file_even_for_a_range()
    {
        var full = workspace.Write("src/a.cs", string.Join("\n", Enumerable.Range(1, 3000)));

        await Tool.ExecuteAsync(Input(new { path = "/workspace/src/a.cs", start_line = 1, end_line = 1 }), Token);

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(full))), tracker.HashOf("src/a.cs"));
    }

    [Fact]
    public async Task A_binary_file_is_refused()
    {
        workspace.WriteBytes("image.png", [0x89, 0x50, 0x4E, 0x47, 0x00, 0x01]);

        var result = await Tool.ExecuteAsync(Input(new { path = "image.png" }), Token);

        Assert.True(result.IsError);
        Assert.Equal("\"image.png\" is a binary file (6 bytes); read_file only shows text files.", result.Content);
        Assert.Null(tracker.HashOf("image.png"));
    }

    [Fact]
    public async Task Utf16_with_a_bom_is_text()
    {
        workspace.WriteBytes("u.txt", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("hallo\nwelt")]);

        var result = await Tool.ExecuteAsync(Input(new { path = "u.txt" }), Token);

        Assert.Equal("1\thallo\n2\twelt", result.Content);
    }

    [Theory]
    [InlineData(5, null, "start_line 5 is beyond the end of the file (2 lines).")]
    [InlineData(0, null, "start_line must be at least 1.")]
    [InlineData(2, 1, "end_line must not be smaller than start_line.")]
    public async Task An_invalid_range_is_an_error(int start, int? end, string expected)
    {
        workspace.Write("a.txt", "x\ny\n");

        var input = end is null ? Input(new { path = "a.txt", start_line = start }) : Input(new { path = "a.txt", start_line = start, end_line = end });
        var result = await Tool.ExecuteAsync(input, Token);

        Assert.True(result.IsError);
        Assert.Equal(expected, result.Content);
    }

    [Theory]
    [InlineData("missing.txt", "File not found: \"missing.txt\".")]
    [InlineData("no/such/dir/a.txt", "File not found: \"no/such/dir/a.txt\".")]
    [InlineData("src", "Invalid path \"src\": it is a directory, not a file.")]
    [InlineData("../secret.txt", "Access denied: \"../secret.txt\" is outside the workspace.")]
    public async Task Errors_go_back_to_the_model(string path, string expected)
    {
        workspace.Write("src/a.cs", "x");
        File.WriteAllText(Path.Join(workspace.Outside, "secret.txt"), "geheim");

        var result = await Tool.ExecuteAsync(Input(new { path }), Token);

        Assert.True(result.IsError);
        Assert.Equal(expected, result.Content);
    }

    [Fact]
    public async Task A_link_to_the_outside_is_refused()
    {
        File.WriteAllText(Path.Join(workspace.Outside, "secret.txt"), "geheim");
        Links.Directory(Path.Join(workspace.Root, "out"), workspace.Outside);

        var result = await Tool.ExecuteAsync(Input(new { path = "out/secret.txt" }), Token);

        Assert.True(result.IsError);
        Assert.Equal("Access denied: \"out/secret.txt\" goes through a link that points outside the workspace.", result.Content);
    }
}
