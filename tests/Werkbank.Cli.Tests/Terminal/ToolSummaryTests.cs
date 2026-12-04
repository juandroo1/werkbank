using System.Text.Json;
using System.Text.Json.Nodes;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Llm;
using Werkbank.Permissions;
using Werkbank.Tools.Files;
using Werkbank.Tools.Paths;
using Werkbank.Tools.Todo;

namespace Werkbank.Cli.Tests.Terminal;

/// <summary>
/// The one-line summary of a tool call reads the parameters the tools really have (task 3.4: search showed nothing
/// because the summary read <c>pattern</c> instead of <c>regex</c>).
/// </summary>
public sealed class ToolSummaryTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-summary-");

    public void Dispose() => root.Delete(recursive: true);

    public static TheoryData<string> ToolNames => ["read_file", "list_files", "search", "edit_file", "write_file", "run_command", "todo_write"];

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void The_summary_shows_the_required_parameters_of_each_tool(string name)
    {
        var tool = Tools().Single(tool => tool.Definition.Name == name);
        var schema = tool.Definition.InputSchema;
        var input = new JsonObject();
        foreach (var required in schema.GetProperty("required").EnumerateArray().Select(property => property.GetString()!))
        {
            input[required] = schema.GetProperty("properties").GetProperty(required).GetProperty("type").GetString() switch
            {
                "string" => JsonValue.Create("value-of-" + required),
                "integer" => JsonValue.Create(1),
                "array" => new JsonArray(),
                _ => new JsonObject(),
            };
        }

        var summary = SessionView.Summary(new ToolUseBlock("toolu_1", name, JsonSerializer.SerializeToElement(input)));

        Assert.NotEqual("", summary);
        if (input.FirstOrDefault(property => property.Value is JsonValue value && value.GetValueKind() == JsonValueKind.String) is { Key: { } key }
            && key is "path" or "pattern" or "regex" or "command")
        {
            Assert.Contains("value-of-" + key, summary, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_tool_of_a_session_is_covered()
    {
        Assert.Equal(ToolNames.Select(row => (string)row.Data), Tools().Select(tool => tool.Definition.Name));
    }

    private IReadOnlyList<Core.Agent.ITool> Tools() =>
        SessionTools.Create(new PathGuard(root.FullName), new ReadTracker(), new TodoList(), new SessionHarness.FakeSandbox(), RuleSet.Empty);
}
