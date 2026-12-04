using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Tools.Todo;

namespace Werkbank.Tools.Tests.Todo;

public sealed class TodoWriteToolTests
{
    private const string Model = "claude-sonnet-5-5";

    private readonly TodoList list = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Writes_the_list_and_counts_the_items()
    {
        var outcome = await Execute("""
            {"items":[
              {"text":"Test reproduzieren","status":"completed"},
              {"text":"  Fehler beheben  ","status":"in_progress"},
              {"text":"Tests laufen lassen","status":"pending"}
            ]}
            """);

        Assert.Equal(ToolOutcome.Success("Todo list updated: 3 items (1 completed, 1 in progress, 1 pending)."), outcome);
        Assert.Equal(
            [
                new TodoItem("Test reproduzieren", TodoStatus.Completed),
                new TodoItem("Fehler beheben", TodoStatus.InProgress),
                new TodoItem("Tests laufen lassen", TodoStatus.Pending),
            ],
            list.Items);
        Assert.Equal("[x] Test reproduzieren\n[>] Fehler beheben\n[ ] Tests laufen lassen", list.Format());
    }

    [Fact]
    public async Task Each_call_replaces_the_whole_list()
    {
        await Execute("""{"items":[{"text":"a","status":"pending"},{"text":"b","status":"pending"}]}""");

        var outcome = await Execute("""{"items":[{"text":"c","status":"in_progress"}]}""");

        Assert.Equal("Todo list updated: 1 item (0 completed, 1 in progress, 0 pending).", outcome.Content);
        Assert.Equal([new TodoItem("c", TodoStatus.InProgress)], list.Items);
    }

    [Fact]
    public async Task An_empty_list_clears_it()
    {
        await Execute("""{"items":[{"text":"a","status":"pending"}]}""");

        var outcome = await Execute("""{"items":[]}""");

        Assert.Equal(ToolOutcome.Success("Todo list cleared."), outcome);
        Assert.Empty(list.Items);
        Assert.Equal("", list.Format());
    }

    [Fact]
    public async Task Changed_reports_every_new_list()
    {
        var seen = new List<IReadOnlyList<TodoItem>>();
        list.Changed += seen.Add;

        await Execute("""{"items":[{"text":"a","status":"pending"}]}""");
        await Execute("""{"items":[]}""");

        Assert.Equal([1, 0], seen.Select(items => items.Count));
    }

    public static TheoryData<string, string> Errors() => new()
    {
        { Items(101), "Too many items: 101; at most 100 are allowed." },
        { """{"items":[{"text":"a","status":"pending"},{"text":"","status":"pending"}]}""", "Item 2 has no text." },
        { """{"items":[{"text":"  \n ","status":"pending"}]}""", "Item 1 has no text." },
        { $$"""{"items":[{"text":"{{new string('x', 501)}}","status":"pending"}]}""", "Item 1 is longer than 500 characters." },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public async Task An_invalid_list_is_an_error_and_keeps_the_old_one(string input, string message)
    {
        await Execute("""{"items":[{"text":"alt","status":"pending"}]}""");
        var changes = 0;
        list.Changed += _ => changes++;

        var outcome = await Execute(input);

        Assert.Equal(ToolOutcome.Error(message), outcome);
        Assert.Equal([new TodoItem("alt", TodoStatus.Pending)], list.Items);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task One_hundred_items_of_500_characters_are_fine()
    {
        var outcome = await Execute(Items(100, new string('x', 500)));

        Assert.False(outcome.IsError);
        Assert.Equal(100, list.Items.Count);
    }

    [Theory]
    [InlineData("""{"items":[{"text":"a","status":"done"}]}""", "Invalid input for todo_write: property \"items[0].status\"")]
    [InlineData("""{}""", "Invalid input for todo_write: missing required property \"items\"")]
    [InlineData("""{"items":[{"text":"a","status":"pending","priority":1}]}""", "Invalid input for todo_write: unknown property \"items[0].priority\"")]
    public async Task The_schema_catches_wrong_input_before_the_tool_runs(string input, string message)
    {
        var replay = Replay(Call("toolu_1", input));

        await Loop(replay).RunAsync("Plane die Arbeit", cancellationToken: Token);

        var result = Result(replay, 1);
        Assert.True(result.IsError);
        Assert.StartsWith(message, result.Content, StringComparison.Ordinal);
        Assert.Empty(list.Items);
    }

    [Fact]
    public async Task A_successful_call_goes_back_to_the_model()
    {
        var replay = Replay(Call("toolu_1", """{"items":[{"text":"Fehler finden","status":"in_progress"}]}"""));

        var run = await Loop(replay).RunAsync("Plane die Arbeit", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.Equal(new ToolResultBlock("toolu_1", "Todo list updated: 1 item (0 completed, 1 in progress, 0 pending)."), Result(replay, 1));
        Assert.Equal("todo_write", Assert.Single(replay.Requests[0].Tools).Name);
        Assert.StartsWith("Keeps a task list for the current work.", replay.Requests[0].Tools[0].Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_goes_back_to_the_model_as_a_tool_error()
    {
        var replay = Replay(Call("toolu_1", """{"items":[{"text":" ","status":"pending"}]}"""));

        await Loop(replay).RunAsync("Plane die Arbeit", cancellationToken: Token);

        Assert.Equal(new ToolResultBlock("toolu_1", "Item 1 has no text.", IsError: true), Result(replay, 1));
    }

    [Fact]
    public void The_history_restores_the_last_valid_list()
    {
        ChatMessage[] history =
        [
            new(ChatRole.User, [new TextBlock("Los")]),
            new(ChatRole.Assistant, [Call("toolu_1", """{"items":[{"text":"a","status":"pending"}]}""")]),
            new(ChatRole.User, [new ToolResultBlock("toolu_1", "Todo list updated: …")]),
            new(ChatRole.Assistant, [Call("toolu_2", """{"items":[{"text":"a","status":"completed"},{"text":"b","status":"in_progress"}]}""")]),
            new(ChatRole.User, [new ToolResultBlock("toolu_2", "Todo list updated: …")]),
            new(ChatRole.Assistant, [Call("toolu_3", """{"items":[{"text":"","status":"pending"}]}""")]),
            new(ChatRole.User, [new ToolResultBlock("toolu_3", "Item 1 has no text.", IsError: true)]),
            new(ChatRole.Assistant, [Call("toolu_4", """{"items":[]}""")]),
            new(ChatRole.User, [new ToolResultBlock("toolu_4", "Denied: plan mode …", IsError: true)]),
        ];

        var restored = TodoList.FromHistory(history);

        Assert.Equal("[x] a\n[>] b", restored.Format());
    }

    [Fact]
    public void Without_a_call_the_restored_list_is_empty()
    {
        Assert.Empty(TodoList.FromHistory([new ChatMessage(ChatRole.User, [new TextBlock("Los")])]).Items);
    }

    private Task<ToolOutcome> Execute(string input) =>
        new TodoWriteTool(list).ExecuteAsync(JsonDocument.Parse(input).RootElement.Clone(), Token);

    private static string Items(int count, string text = "x") =>
        JsonSerializer.Serialize(new { items = Enumerable.Range(0, count).Select(_ => new { text, status = "pending" }) });

    private AgentLoop Loop(IModelClient model) => new(
        model,
        new ToolDispatcher([new TodoWriteTool(list)], AllowAllGate.Instance),
        new AgentOptions { Model = Model, SystemPrompt = "System-Prompt" },
        ModelPricing.Default);

    private static ToolUseBlock Call(string id, string input) => new(id, "todo_write", JsonDocument.Parse(input).RootElement.Clone());

    private static ReplayModelClient Replay(ToolUseBlock call) => new(new ReplayScript([
        Response(StopReason.ToolUse, call),
        Response(StopReason.EndTurn, new TextBlock("Fertig.")),
    ]));

    private static ToolResultBlock Result(ReplayModelClient replay, int request) =>
        Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[request].Messages[^1].Content));

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };
}
