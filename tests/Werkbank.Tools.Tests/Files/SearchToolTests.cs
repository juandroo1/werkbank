using System.Diagnostics;

using Werkbank.Tools.Files;
using Werkbank.Tools.Tests.Paths;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

public sealed class SearchToolTests : IDisposable
{
    private readonly TestWorkspace workspace = new();

    public SearchToolTests()
    {
        workspace.Write("src/order.cs", "class OrderService\n{\n    void Save() { }\n}\n");
        workspace.Write("src/test.py", "def test_order():\n    assert Order\n");
        workspace.Write("README.md", "Werkbank order docs\n");
        workspace.Write(".git/config", "[core] OrderService\n");
    }

    private SearchTool Tool => new(workspace.Guard);

    public void Dispose() => workspace.Dispose();

    [Fact]
    public async Task Finds_lines_with_file_and_line_number()
    {
        var result = await Tool.ExecuteAsync(Input(new { regex = "Order" }), Token);

        Assert.False(result.IsError);
        Assert.Equal("src/order.cs:1: class OrderService\nsrc/test.py:2:     assert Order", result.Content);
    }

    [Fact]
    public async Task Is_case_sensitive_unless_the_regex_says_otherwise()
    {
        var result = await Tool.ExecuteAsync(Input(new { regex = "(?i)order" }), Token);

        Assert.Equal("README.md:1: Werkbank order docs\nsrc/order.cs:1: class OrderService\nsrc/test.py:1: def test_order():\nsrc/test.py:2:     assert Order", result.Content);
    }

    [Fact]
    public async Task Glob_and_path_narrow_the_search()
    {
        var byGlob = await Tool.ExecuteAsync(Input(new { regex = "Order", glob = "**/*.py" }), Token);
        var byFile = await Tool.ExecuteAsync(Input(new { regex = "Save", path = "src/order.cs" }), Token);
        var byDirectory = await Tool.ExecuteAsync(Input(new { regex = "order", path = "src", glob = "*.py" }), Token);

        Assert.Equal("src/test.py:2:     assert Order", byGlob.Content);
        Assert.Equal("src/order.cs:3:     void Save() { }", byFile.Content);
        Assert.Equal("src/test.py:1: def test_order():", byDirectory.Content);
    }

    [Fact]
    public async Task Skips_binary_ignored_and_linked_files()
    {
        workspace.WriteBytes("bin.dat", [.. "Order"u8, 0, 1]);
        workspace.Write(".gitignore", "ignored/\n");
        workspace.Write("ignored/a.txt", "Order");
        File.WriteAllText(Path.Join(workspace.Outside, "secret.txt"), "Order secret");
        Links.Directory(Path.Join(workspace.Root, "out"), workspace.Outside);

        var result = await Tool.ExecuteAsync(Input(new { regex = "Order" }), Token);

        Assert.Equal("src/order.cs:1: class OrderService\nsrc/test.py:2:     assert Order", result.Content);
    }

    [Fact]
    public async Task Skips_files_over_10_mb_and_says_so()
    {
        workspace.Write("huge.txt", "Order\n" + new string('x', 11 * 1024 * 1024));

        var result = await Tool.ExecuteAsync(Input(new { regex = "Save" }), Token);

        Assert.Equal("src/order.cs:3:     void Save() { }\n[Skipped 1 files over 10 MB.]", result.Content);
    }

    [Fact]
    public async Task Stops_after_200_matches()
    {
        workspace.Write("many.txt", string.Join("\n", Enumerable.Range(1, 300).Select(index => $"hit {index}")));

        var result = await Tool.ExecuteAsync(Input(new { regex = "hit", path = "many.txt" }), Token);

        var lines = result.Content.Split('\n');
        Assert.Equal(201, lines.Length);
        Assert.Equal("many.txt:200: hit 200", lines[199]);
        Assert.Equal("[Showing the first 200 matches; there are more. Use a narrower regex, path or glob.]", lines[200]);
    }

    [Fact]
    public async Task Exactly_200_matches_are_not_cut()
    {
        workspace.Write("many.txt", string.Join("\n", Enumerable.Range(1, 200).Select(index => $"hit {index}")));

        var result = await Tool.ExecuteAsync(Input(new { regex = "hit", path = "many.txt" }), Token);

        Assert.Equal(200, result.Content.Split('\n').Length);
    }

    [Fact]
    public async Task Cuts_long_lines()
    {
        workspace.Write("min.js", "Order" + new string('a', 995));

        var result = await Tool.ExecuteAsync(Input(new { regex = "Order", path = "min.js" }), Token);

        Assert.Equal($"min.js:1: Order{new string('a', 495)} [... line cut at 500 of 1000 characters]", result.Content);
    }

    [Theory]
    [InlineData("(unclosed")]
    [InlineData("foo(?=bar)")]
    [InlineData(@"(a)\1")]
    public async Task An_invalid_or_unsupported_regex_is_an_error(string regex)
    {
        var result = await Tool.ExecuteAsync(Input(new { regex }), Token);

        Assert.True(result.IsError);
        Assert.StartsWith("Invalid regex: ", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_catastrophic_regex_stays_fast()
    {
        workspace.Write("redos.txt", new string('a', 50_000) + "!");
        var watch = Stopwatch.StartNew();

        var result = await Tool.ExecuteAsync(Input(new { regex = "^(a+)+$", path = "redos.txt" }), Token);

        Assert.False(result.IsError);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task No_match_is_not_an_error()
    {
        var result = await Tool.ExecuteAsync(Input(new { regex = "Nirgends" }), Token);

        Assert.False(result.IsError);
        Assert.Equal("No matches for /Nirgends/ in the workspace.", result.Content);
    }

    [Theory]
    [InlineData("nope", "Directory not found: \"nope\".")]
    [InlineData("../x", "Access denied: \"../x\" is outside the workspace.")]
    public async Task A_bad_path_is_an_error(string path, string expected)
    {
        var result = await Tool.ExecuteAsync(Input(new { regex = "x", path }), Token);

        Assert.True(result.IsError);
        Assert.Equal(expected, result.Content);
    }
}
