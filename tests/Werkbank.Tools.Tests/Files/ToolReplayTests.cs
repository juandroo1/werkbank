using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Tools.Files;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

/// <summary>The file tools in the agent loop, with recorded model responses (never the real API).</summary>
public sealed class ToolReplayTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";

    private readonly TestWorkspace workspace = new();

    public ToolReplayTests()
    {
        workspace.Write("src/OrderService.cs", "class OrderService\n{\n}\n");
    }

    public void Dispose() => workspace.Dispose();

    [Theory]
    [InlineData("read_file", """{"path":"src/OrderService.cs","end_line":1}""", "1\tclass OrderService\n[Lines 1-1 of 3 shown. Use start_line and end_line to read more.]")]
    [InlineData("list_files", """{"pattern":"**/*.cs"}""", "src/OrderService.cs")]
    [InlineData("search", """{"regex":"class \\w+"}""", "src/OrderService.cs:1: class OrderService")]
    [InlineData("write_file", """{"path":"src/New.cs","content":"class New\n{\n}\n"}""", "Created \"src/New.cs\" (3 lines).")]
    public async Task A_successful_call_goes_back_to_the_model(string tool, string input, string expected)
    {
        var result = await Run(tool, input);

        Assert.Equal(new ToolResultBlock("toolu_1", expected), result);
    }

    [Theory]
    [InlineData("read_file", """{"path":"/etc/passwd"}""", "Access denied: \"/etc/passwd\" is outside the workspace.")]
    [InlineData("list_files", """{"pattern":"*","path":"missing"}""", "Directory not found: \"missing\".")]
    [InlineData("search", """{"regex":"(?<=a)b"}""", null)]
    [InlineData("read_file", """{"path":"a.txt","lines":3}""", "Invalid input for read_file: unknown property \"lines\"")]
    [InlineData("edit_file", """{"path":"src/OrderService.cs","old_text":"class","new_text":"record"}""", "\"src/OrderService.cs\" has not been read in this session.")]
    [InlineData("write_file", """{"path":".git/config","content":"x"}""", "Access denied: \".git/config\" is inside .git/ or .werkbank/")]
    public async Task An_error_goes_back_to_the_model_as_a_tool_error(string tool, string input, string? expected)
    {
        var result = await Run(tool, input);

        Assert.True(result.IsError);
        if (expected is not null)
        {
            Assert.StartsWith(expected, result.Content, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Read_then_edit_in_one_session()
    {
        var replay = new ReplayModelClient(new ReplayScript([
            Response(StopReason.ToolUse, Call("toolu_1", "read_file", """{"path":"src/OrderService.cs"}""")),
            Response(StopReason.ToolUse, Call("toolu_2", "edit_file", """{"path":"src/OrderService.cs","old_text":"class OrderService","new_text":"sealed class OrderService"}""")),
            Answer(),
        ]));

        var run = await Loop(replay).RunAsync("Mach die Klasse sealed", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        var result = Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[2].Messages[^1].Content));
        Assert.False(result.IsError);
        Assert.Equal(
            "Replaced 1 occurrence in \"src/OrderService.cs\".\n--- a/src/OrderService.cs\n+++ b/src/OrderService.cs\n@@ -1,3 +1,3 @@\n-class OrderService\n+sealed class OrderService\n {\n }",
            result.Content);
        Assert.Equal("sealed class OrderService\n{\n}\n", File.ReadAllText(Path.Join(workspace.Root, "src", "OrderService.cs")));
    }

    [Fact]
    public async Task The_descriptions_come_from_the_prompts_folder()
    {
        var replay = new ReplayModelClient(new ReplayScript([Answer()]));

        await Loop(replay).RunAsync("Hallo", cancellationToken: Token);

        var tools = Assert.Single(replay.Requests).Tools;
        Assert.Equal(["read_file", "list_files", "search", "edit_file", "write_file"], tools.Select(tool => tool.Name));
        Assert.Equal([false, false, false, true, true], tools.Select(tool => tool.EagerInputStreaming));
        Assert.All(tools, tool => Assert.DoesNotContain("\r", tool.Description, StringComparison.Ordinal));
        Assert.StartsWith("Reads a text file from the workspace", tools[0].Description, StringComparison.Ordinal);
    }

    private async Task<ToolResultBlock> Run(string tool, string input)
    {
        var replay = new ReplayModelClient(new ReplayScript([Response(StopReason.ToolUse, Call("toolu_1", tool, input)), Answer()]));

        var run = await Loop(replay).RunAsync("Schau dir den Code an", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        return Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[1].Messages[^1].Content));
    }

    private static ToolUseBlock Call(string id, string tool, string input) => new(id, tool, JsonDocument.Parse(input).RootElement.Clone());

    private AgentLoop Loop(IModelClient model)
    {
        var tracker = new ReadTracker();
        return new(
            model,
            new ToolDispatcher(
                [
                    new ReadFileTool(workspace.Guard, tracker),
                    new ListFilesTool(workspace.Guard),
                    new SearchTool(workspace.Guard),
                    new EditFileTool(workspace.Guard, tracker),
                    new WriteFileTool(workspace.Guard, tracker),
                ],
                AllowAllGate.Instance),
            new AgentOptions { Model = Model, SystemPrompt = "System-Prompt" },
            ModelPricing.Default);
    }

    private static ModelResponse Answer() => Response(StopReason.EndTurn, new TextBlock("Fertig."));

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };
}
