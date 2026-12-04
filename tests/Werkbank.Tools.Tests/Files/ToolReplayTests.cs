using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Tools.Files;

using static Werkbank.Tools.Tests.Files.TestWorkspace;

namespace Werkbank.Tools.Tests.Files;

/// <summary>The read tools in the agent loop, with recorded model responses (never the real API).</summary>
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
    public async Task The_descriptions_come_from_the_prompts_folder()
    {
        var replay = new ReplayModelClient(new ReplayScript([Answer()]));

        await Loop(replay).RunAsync("Hallo", cancellationToken: Token);

        var tools = Assert.Single(replay.Requests).Tools;
        Assert.Equal(["read_file", "list_files", "search"], tools.Select(tool => tool.Name));
        Assert.All(tools, tool => Assert.DoesNotContain("\r", tool.Description, StringComparison.Ordinal));
        Assert.StartsWith("Reads a text file from the workspace", tools[0].Description, StringComparison.Ordinal);
    }

    private async Task<ToolResultBlock> Run(string tool, string input)
    {
        var call = new ToolUseBlock("toolu_1", tool, JsonDocument.Parse(input).RootElement.Clone());
        var replay = new ReplayModelClient(new ReplayScript([Response(StopReason.ToolUse, call), Answer()]));

        var run = await Loop(replay).RunAsync("Schau dir den Code an", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        return Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[1].Messages[^1].Content));
    }

    private AgentLoop Loop(IModelClient model) => new(
        model,
        new ToolDispatcher([new ReadFileTool(workspace.Guard, new ReadTracker()), new ListFilesTool(workspace.Guard), new SearchTool(workspace.Guard)], AllowAllGate.Instance),
        new AgentOptions { Model = Model, SystemPrompt = "System-Prompt" },
        ModelPricing.Default);

    private static ModelResponse Answer() => Response(StopReason.EndTurn, new TextBlock("Fertig."));

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };
}
