using Werkbank.Tools.Files;
using Werkbank.Tools.Prompts;
using Werkbank.Tools.Tests.Files;

namespace Werkbank.Tools.Tests.Prompts;

public sealed class PromptVariantsTests : IDisposable
{
    private static readonly string[] Tools = ["read_file", "list_files", "search", "edit_file", "write_file", "run_command", "todo_write"];

    private readonly TestWorkspace workspace = new();

    public void Dispose() => workspace.Dispose();

    [Fact]
    public void Lines_follow_the_tools_and_lose_their_marker()
    {
        const string text = "a\n[if edit_file] - with edit\n[if !edit_file] - without edit\n[if todo_write] - plan\nz";

        Assert.Equal("a\n- with edit\n- plan\nz", PromptVariants.Render(text, PromptVariants.None));
        Assert.Equal("a\n- without edit\n- plan\nz", PromptVariants.Render(text, Set("edit_file")));
        Assert.Equal("a\n- without edit\nz", PromptVariants.Render(text, Set("edit_file", "todo_write")));
    }

    [Fact]
    public void Text_without_markers_is_unchanged()
    {
        const string text = "line [if edit_file] in the middle\n\n- [if x]\n";

        Assert.Equal(text, PromptVariants.Render(text, Set("edit_file")));
    }

    [Theory]
    [InlineData("[if run_command] - never")]
    [InlineData("[if !read_file] - never")]
    [InlineData("[if edit_file]- no space")]
    public void Markers_only_name_tools_an_ablation_can_leave_out(string line)
    {
        Assert.Throws<InvalidOperationException>(() => PromptVariants.Render(line, PromptVariants.None));
    }

    [Fact]
    public void The_default_prompts_have_no_markers_left()
    {
        Assert.DoesNotContain("[if ", SystemPrompt.Base, StringComparison.Ordinal);
        foreach (var tool in Tools)
        {
            Assert.DoesNotContain("[if ", ToolPrompts.Description(tool), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("edit_file")]
    [InlineData("todo_write")]
    public void Without_a_tool_no_prompt_mentions_it(string left)
    {
        var disabled = Set(left);
        var prompt = SystemPrompt.Build(new SystemPromptEnvironment(new DateOnly(2026, 12, 5), "Python", "werkbank/sandbox-python:3", false) { DisabledTools = disabled }, workspace.Guard).Text;

        Assert.DoesNotContain(left, prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("[if ", prompt, StringComparison.Ordinal);
        foreach (var tool in Tools.Where(tool => tool != left))
        {
            var description = ToolPrompts.Description(tool, disabled);
            Assert.DoesNotContain(left, description, StringComparison.Ordinal);
            Assert.DoesNotContain("[if ", description, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Without_the_edit_tool_files_are_changed_with_write_file()
    {
        var prompt = SystemPrompt.BaseWithout(Set("edit_file"));

        Assert.Contains("- Change files with write_file: read the file, then write it again in full with your change.", prompt, StringComparison.Ordinal);
        Assert.Contains("For work with several steps, keep a task list with todo_write.", prompt, StringComparison.Ordinal);
    }

    private static HashSet<string> Set(params string[] tools) => new(tools, StringComparer.Ordinal);
}
