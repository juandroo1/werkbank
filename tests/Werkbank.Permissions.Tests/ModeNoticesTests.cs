using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Sessions;
using Werkbank.Tools.Files;
using Werkbank.Tools.Todo;

using static Werkbank.Permissions.Tests.TestWorkspace;

namespace Werkbank.Permissions.Tests;

public sealed class ModeNoticesTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";

    private readonly TestWorkspace workspace = new();
    private readonly MemoryAuditLog audit = new();

    public void Dispose() => workspace.Dispose();

    [Theory]
    [InlineData(PermissionMode.Plan, false, "Permission mode: plan. This mode is read-only: read_file, list_files, search and todo_write work; edit_file, write_file and run_command will be denied. Investigate and propose changes instead of making them.")]
    [InlineData(PermissionMode.Plan, true, "Permission mode: plan. This mode is read-only: read_file, list_files, search and todo_write work; edit_file, write_file and run_command will be denied. Investigate and propose changes instead of making them.")]
    [InlineData(PermissionMode.Default, false, "Permission mode: default. The user is asked before each file change and each command.")]
    [InlineData(PermissionMode.Default, true, "Permission mode: default. The user is asked before each file change and each command. This run is headless, so anything that needs approval will be denied.")]
    [InlineData(PermissionMode.AutoEdit, false, "Permission mode: auto-edit. File changes run without asking; commands need the user's approval.")]
    [InlineData(PermissionMode.AutoEdit, true, "Permission mode: auto-edit. File changes run without asking; commands need the user's approval. This run is headless, so anything that needs approval will be denied.")]
    [InlineData(PermissionMode.Auto, false, "Permission mode: auto. File changes and commands run without asking, inside the sandbox. Deny rules still apply.")]
    [InlineData(PermissionMode.Auto, true, "Permission mode: auto. File changes and commands run without asking, inside the sandbox. Deny rules still apply.")]
    public void Each_mode_has_its_notice(PermissionMode mode, bool headless, string expected)
    {
        Assert.Equal(expected, ModeNotices.Text(mode, headless));
    }

    [Fact]
    public async Task Start_mode_and_change_reach_the_model_while_system_prompt_and_tools_stay_the_same()
    {
        workspace.Write("src/App.cs", "class App {}\n");
        var replay = new ReplayModelClient(new ReplayScript([
            Response(StopReason.ToolUse, Call("toolu_1", "write_file", """{"path":"src/New.cs","content":"x"}""")),
            Response(StopReason.EndTurn, new TextBlock("Plan: neue Datei.")),
            Response(StopReason.ToolUse, Call("toolu_2", "write_file", """{"path":"src/New.cs","content":"x"}""")),
            Response(StopReason.EndTurn, new TextBlock("Erledigt.")),
        ]));
        var store = new SessionStore(Path.Join(workspace.Home, "sessions"));
        var (tools, options) = Session();
        using var writer = store.Create(Core.Configuration.LlmBackend.Replay, workspace.Root, options, [.. tools.Select(tool => tool.Definition)]);
        var gate = new PermissionGate(workspace.Guard, new LoadedRules(RuleSet.Empty, [], []), PermissionMode.Plan, audit, prompt: null);
        var loop = new AgentLoop(replay, new ToolDispatcher(tools, gate), options, ModelPricing.Default, writer);

        loop.AnnounceMode(gate, headless: true);
        await loop.RunAsync("Leg eine Datei an", cancellationToken: Token);
        Assert.True(loop.ChangeMode(gate, PermissionMode.AutoEdit, headless: true));
        Assert.False(loop.ChangeMode(gate, PermissionMode.AutoEdit, headless: true));
        await loop.RunAsync("Jetzt umsetzen", cancellationToken: Token);

        Assert.Equal(ModeNotices.Text(PermissionMode.Plan, true), SystemText(replay.Requests[0].Messages[1]));
        Assert.StartsWith("Denied: plan mode is read-only", Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[1].Messages[^1].Content)).Content, StringComparison.Ordinal);
        var third = replay.Requests[2].Messages;
        Assert.Equal([ChatRole.User, ChatRole.System], third.Skip(third.Count - 2).Select(message => message.Role));
        Assert.Equal(ModeNotices.Text(PermissionMode.AutoEdit, true), SystemText(third[^1]));
        Assert.False(Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[3].Messages[^1].Content)).IsError);

        Assert.Single(replay.Requests.Select(request => request.System).Distinct());
        Assert.Single(replay.Requests.Select(request => JsonSerializer.Serialize(request.Tools, ModelJson.Options)).Distinct());
        Assert.Single(audit.Entries.OfType<ModeChangedEvent>());

        var saved = store.Load(writer.SessionId);
        Assert.Equal(2, saved.Messages.Count(message => message.Role == ChatRole.System));
    }

    private (ITool[] Tools, AgentOptions Options) Session()
    {
        var tracker = new ReadTracker();
        ITool[] tools =
        [
            new ReadFileTool(workspace.Guard, tracker),
            new ListFilesTool(workspace.Guard),
            new SearchTool(workspace.Guard),
            new EditFileTool(workspace.Guard, tracker),
            new WriteFileTool(workspace.Guard, tracker),
            new TodoWriteTool(new TodoList()),
        ];
        return (tools, new AgentOptions { Model = Model, SystemPrompt = "System-Prompt" });
    }

    private static string SystemText(ChatMessage message)
    {
        Assert.Equal(ChatRole.System, message.Role);
        return Assert.IsType<TextBlock>(Assert.Single(message.Content)).Text;
    }

    private static ToolUseBlock Call(string id, string tool, string input) => new(id, tool, JsonDocument.Parse(input).RootElement.Clone());

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };
}
