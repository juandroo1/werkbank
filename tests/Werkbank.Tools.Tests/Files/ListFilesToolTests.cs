using Werkbank.Tools.Files;
using Werkbank.Tools.Tests.Paths;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

public sealed class ListFilesToolTests : IDisposable
{
    private readonly TestWorkspace workspace = new();

    public ListFilesToolTests()
    {
        workspace.Write("README.md", "# x");
        workspace.Write("docs/guide.md", "g");
        workspace.Write("src/b.cs", "b");
        workspace.Write("src/a.cs", "a");
        workspace.Write("src/deep/c.cs", "c");
        workspace.Write(".git/config", "[core]");
        workspace.Write(".git/HEAD.cs", "x");
    }

    private ListFilesTool Tool => new(workspace.Guard);

    public void Dispose() => workspace.Dispose();

    [Fact]
    public async Task Lists_matching_files_sorted_by_path_without_git()
    {
        var result = await Tool.ExecuteAsync(Input(new { pattern = "**/*.cs" }), Token);

        Assert.False(result.IsError);
        Assert.Equal("src/a.cs\nsrc/b.cs\nsrc/deep/c.cs", result.Content);
    }

    [Fact]
    public async Task A_single_star_stays_in_one_directory()
    {
        var result = await Tool.ExecuteAsync(Input(new { pattern = "*.md" }), Token);

        Assert.Equal("README.md", result.Content);
    }

    [Fact]
    public async Task The_pattern_is_relative_to_path_and_the_result_to_the_workspace()
    {
        var result = await Tool.ExecuteAsync(Input(new { pattern = "*.cs", path = "src" }), Token);

        Assert.Equal("src/a.cs\nsrc/b.cs", result.Content);
    }

    [Fact]
    public async Task Respects_gitignore_files_and_info_exclude()
    {
        workspace.Write(".gitignore", "bin/\n*.log\n!keep.log\n");
        workspace.Write("src/.gitignore", "generated.cs\n");
        workspace.Write(".git/info/exclude", "local.txt\n");
        workspace.Write("bin/out.dll", "x");
        workspace.Write("src/bin/x.cs", "x");
        workspace.Write("app.log", "x");
        workspace.Write("keep.log", "x");
        workspace.Write("src/generated.cs", "x");
        workspace.Write("generated.cs", "x");
        workspace.Write("local.txt", "x");

        var result = await Tool.ExecuteAsync(Input(new { pattern = "**" }), Token);

        Assert.Equal(".gitignore\nREADME.md\ndocs/guide.md\ngenerated.cs\nkeep.log\nsrc/.gitignore\nsrc/a.cs\nsrc/b.cs\nsrc/deep/c.cs", result.Content);
    }

    [Fact]
    public async Task Gitignore_files_above_the_start_apply()
    {
        workspace.Write(".gitignore", "deep/\n");

        var result = await Tool.ExecuteAsync(Input(new { pattern = "**", path = "src" }), Token);

        Assert.Equal("src/a.cs\nsrc/b.cs", result.Content);
    }

    [Fact]
    public async Task Links_are_listed_but_not_followed()
    {
        File.WriteAllText(Path.Join(workspace.Outside, "secret.cs"), "geheim");
        Links.Directory(Path.Join(workspace.Root, "out"), workspace.Outside);
        Links.Directory(Path.Join(workspace.Root, "loop"), workspace.Root);

        var result = await Tool.ExecuteAsync(Input(new { pattern = "**" }), Token);

        Assert.Equal("README.md\ndocs/guide.md\nloop\nout\nsrc/a.cs\nsrc/b.cs\nsrc/deep/c.cs", result.Content);
    }

    [Fact]
    public async Task Stops_after_500_files()
    {
        for (var index = 0; index < 510; index++)
        {
            workspace.Write($"many/f{index:D3}.txt", "");
        }

        var result = await Tool.ExecuteAsync(Input(new { pattern = "many/*.txt" }), Token);

        var lines = result.Content.Split('\n');
        Assert.Equal(501, lines.Length);
        Assert.Equal("many/f499.txt", lines[499]);
        Assert.Equal("[Showing the first 500 of 510 files. Use a narrower pattern or path.]", lines[500]);
    }

    [Fact]
    public async Task No_match_is_not_an_error()
    {
        var result = await Tool.ExecuteAsync(Input(new { pattern = "*.py" }), Token);

        Assert.False(result.IsError);
        Assert.Equal("No files match \"*.py\" in the workspace.", result.Content);
    }

    [Theory]
    [InlineData("nope", "Directory not found: \"nope\".")]
    [InlineData("README.md", "Directory not found: \"README.md\".")]
    [InlineData("..", "Access denied: \"..\" is outside the workspace.")]
    [InlineData("C:\\Windows", null)]
    public async Task A_bad_path_is_an_error(string path, string? expected)
    {
        var result = await Tool.ExecuteAsync(Input(new { pattern = "*", path }), Token);

        Assert.True(result.IsError);
        if (expected is not null)
        {
            Assert.Equal(expected, result.Content);
        }
    }
}
