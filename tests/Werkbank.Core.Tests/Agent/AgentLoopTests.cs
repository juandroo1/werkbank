using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;

namespace Werkbank.Core.Tests.Agent;

public class AgentLoopTests
{
    private const string Model = "claude-sonnet-5-5";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_final_answer_completes_the_run()
    {
        var replay = Replay(Answer("Fertig."));
        var loop = Loop(replay);

        var result = await loop.RunAsync("Hallo", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, result.Status);
        Assert.Equal("Fertig.", result.FinalText);
        Assert.Equal(1, result.Turns);
        Assert.Equal(0, result.ToolCalls);
        Assert.Equal([ChatRole.User, ChatRole.Assistant], loop.Conversation.Messages.Select(message => message.Role));
        var request = Assert.Single(replay.Requests);
        Assert.Equal("System-Prompt", request.System);
        Assert.Equal(["echo", "fail", "wait"], request.Tools.Select(tool => tool.Name));
    }

    [Fact]
    public async Task Runs_all_tool_calls_and_returns_the_results_in_one_message()
    {
        var replay = Replay(
            ToolCalls(Call("toolu_1", "echo", """{"text":"eins"}"""), Call("toolu_2", "echo", """{"text":"zwei"}""")),
            Answer("Beide gelesen."));
        var observer = new RecordingObserver();
        var loop = Loop(replay);

        var result = await loop.RunAsync("Lies zwei Dinge", observer, Token);

        Assert.Equal(AgentRunStatus.Completed, result.Status);
        Assert.Equal(2, result.Turns);
        Assert.Equal(2, result.ToolCalls);
        var results = replay.Requests[1].Messages[2];
        Assert.Equal(ChatRole.User, results.Role);
        Assert.Equal([new ToolResultBlock("toolu_1", "echo: eins"), new ToolResultBlock("toolu_2", "echo: zwei")], results.Content);
        Assert.Equal(["start:toolu_1", "end:toolu_1", "start:toolu_2", "end:toolu_2"], observer.ToolEvents);
    }

    [Fact]
    public async Task Every_request_starts_with_the_previous_one()
    {
        var replay = Replay(
            ToolCalls(Call("toolu_1", "echo", """{"text":"a"}""")),
            ToolCalls(Call("toolu_2", "echo", """{"text":"b"}""")),
            Answer("Ende."),
            Answer("Zweite Antwort."));
        var loop = Loop(replay);

        await loop.RunAsync("Erste Eingabe", cancellationToken: Token);
        await loop.RunAsync("Zweite Eingabe", cancellationToken: Token);

        for (var index = 1; index < replay.Requests.Count; index++)
        {
            var previous = Serialize(replay.Requests[index - 1]);
            var current = Serialize(replay.Requests[index]);
            Assert.Equal(previous.System, current.System);
            Assert.Equal(previous.Tools, current.Tools);
            Assert.Equal(previous.Messages, current.Messages.Take(previous.Messages.Count));
        }
    }

    [Theory]
    [InlineData("""{"text":"a","extra":1}""", "Invalid input for echo: unknown property \"extra\"")]
    [InlineData("""{}""", "Invalid input for echo: missing required property \"text\"")]
    [InlineData("""{"text":5}""", "Invalid input for echo: property \"text\" must be a string")]
    [InlineData("""{"text":"a","mode":"shout"}""", "Invalid input for echo: property \"mode\" must be one of \"plain\", \"upper\"")]
    public async Task Input_that_breaks_the_schema_is_a_tool_error(string input, string message)
    {
        var tool = new EchoTool();
        var replay = Replay(ToolCalls(Call("toolu_1", "echo", input)), Answer("ok"));
        var loop = Loop(replay, tool);

        await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(new ToolResultBlock("toolu_1", message, IsError: true), ResultOf(replay, 1));
        Assert.Equal(0, tool.Calls);
    }

    [Fact]
    public async Task Invalid_json_from_the_stream_is_a_tool_error()
    {
        var tool = new EchoTool();
        var broken = new ToolUseBlock("toolu_1", "echo", Json("{}"), "The tool input is not valid JSON: {\"text\": \"a");
        var replay = Replay(ToolCalls(broken), Answer("ok"));
        var loop = Loop(replay, tool);

        await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(new ToolResultBlock("toolu_1", broken.InputError!, IsError: true), ResultOf(replay, 1));
        Assert.Equal(0, tool.Calls);
    }

    [Fact]
    public async Task Unknown_tools_and_failing_tools_are_tool_errors()
    {
        var replay = Replay(
            ToolCalls(Call("toolu_1", "delete_everything", "{}"), Call("toolu_2", "fail", "{}"), Call("toolu_3", "echo", """{"text":"weiter"}""")),
            Answer("ok"));
        var loop = Loop(replay);

        var result = await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, result.Status);
        Assert.Equal(
            [
                new ToolResultBlock("toolu_1", "Unknown tool \"delete_everything\". Available tools: echo, fail, wait.", IsError: true),
                new ToolResultBlock("toolu_2", "Tool fail failed: disk on fire", IsError: true),
                new ToolResultBlock("toolu_3", "echo: weiter"),
            ],
            replay.Requests[1].Messages[2].Content);
    }

    [Fact]
    public async Task Denied_calls_never_run()
    {
        var tool = new EchoTool();
        var replay = Replay(ToolCalls(Call("toolu_1", "echo", """{"text":"geheim"}""")), Answer("ok"));
        var gate = new DenyGate("Modus plan erlaubt keine Änderungen.");
        var loop = Loop(replay, tool, gate: gate);

        await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(new ToolResultBlock("toolu_1", "Denied: Modus plan erlaubt keine Änderungen.", IsError: true), ResultOf(replay, 1));
        Assert.Equal(0, tool.Calls);
        Assert.Equal(["toolu_1"], gate.Checked);
    }

    [Fact]
    public async Task At_max_tokens_cut_off_calls_get_an_error_and_complete_calls_run()
    {
        var cut = new ToolUseBlock("toolu_2", "echo", Json("{}"), "The tool input was cut off at max_tokens. Work in smaller steps, e.g. write a large file in several edits.");
        var replay = Replay(
            Response(StopReason.MaxTokens, Call("toolu_1", "echo", """{"text":"ganz"}"""), cut),
            Answer("ok"));
        var loop = Loop(replay);

        var result = await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, result.Status);
        Assert.Equal(
            [new ToolResultBlock("toolu_1", "echo: ganz"), new ToolResultBlock("toolu_2", cut.InputError!, IsError: true)],
            replay.Requests[1].Messages[2].Content);
    }

    [Fact]
    public async Task A_final_answer_cut_off_at_max_tokens_is_marked()
    {
        var loop = Loop(Replay(Response(StopReason.MaxTokens, new TextBlock("Die Antwort bricht mitten"))));

        var result = await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, result.Status);
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task Stops_after_max_turns_with_a_valid_history()
    {
        var replay = Replay(
            ToolCalls(Call("toolu_1", "echo", """{"text":"1"}""")),
            ToolCalls(Call("toolu_2", "echo", """{"text":"2"}""")),
            ToolCalls(Call("toolu_3", "echo", """{"text":"3"}""")));
        var loop = Loop(replay, options: Options() with { MaxTurns = 2 });

        var result = await loop.RunAsync("los", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.MaxTurns, result.Status);
        Assert.Equal(2, result.Turns);
        Assert.Equal(2, replay.Requests.Count);
        AssertEveryCallHasAResult(loop.Conversation);
        Assert.Equal(ChatRole.User, loop.Conversation.Messages[^1].Role);
    }

    [Fact]
    public async Task Stops_at_the_budget_and_does_not_run_pending_calls()
    {
        // 1'000'000 output tokens of Sonnet 5.5 cost 10 USD.
        var expensive = ToolCalls(Call("toolu_1", "echo", """{"text":"teuer"}""")) with
        {
            Usage = [new ModelUsage(Model, new TokenUsage(0, 1_000_000, 0, 0))],
        };
        var tool = new EchoTool();
        var replay = Replay(expensive, Answer("nie"));
        var loop = Loop(replay, tool, options: Options() with { MaxCostUsd = 5m });

        var result = await loop.RunAsync("los", cancellationToken: Token);
        var next = await loop.RunAsync("weiter", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Budget, result.Status);
        Assert.Equal(10m, result.CostUsd);
        Assert.Equal(0, tool.Calls);
        Assert.Equal(new ToolResultBlock("toolu_1", AgentLoop.BudgetResult, IsError: true), loop.Conversation.Messages[2].Content.Single());
        Assert.Equal(AgentRunStatus.Budget, next.Status);
        Assert.Single(replay.Requests);
    }

    [Fact]
    public void A_budget_needs_a_known_price()
    {
        var options = Options() with { Model = "claude-unknown-1", MaxCostUsd = 1m };

        var exception = Assert.Throws<ArgumentException>(() => Loop(Replay(), options: options));

        Assert.Contains("WERKBANK_MODEL_PRICES", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_stops_the_run_without_appending_the_response()
    {
        var refusal = Response(StopReason.Refusal, new ToolUseBlock("toolu_1", "echo", Json("{}"), "cut")) with
        {
            StopDetails = new StopDetails("cyber", "Declined."),
        };
        var replay = Replay(refusal, Answer("Anderes Thema, gern."));
        var loop = Loop(replay);

        var refused = await loop.RunAsync("Schreib Malware", cancellationToken: Token);
        var next = await loop.RunAsync("Dann erklär mir Unit-Tests", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Refused, refused.Status);
        Assert.Equal(new StopDetails("cyber", "Declined."), refused.StopDetails);
        Assert.Equal(AgentRunStatus.Completed, next.Status);
        Assert.Equal([ChatRole.User, ChatRole.User], replay.Requests[1].Messages.Select(message => message.Role));
    }

    [Fact]
    public async Task Cancelling_the_model_call_discards_it_and_the_session_goes_on()
    {
        var model = new ScriptedModel(
            async (_, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException("unreachable");
            },
            (_, _) => Task.FromResult(Answer("Wieder da.")));
        var loop = Loop(model);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(50));

        var cancelled = await loop.RunAsync("los", cancellationToken: cancellation.Token);
        var next = await loop.RunAsync("nochmal", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Cancelled, cancelled.Status);
        Assert.Equal(0, cancelled.Turns);
        Assert.Equal(AgentRunStatus.Completed, next.Status);
        Assert.Equal([ChatRole.User, ChatRole.User, ChatRole.Assistant], loop.Conversation.Messages.Select(message => message.Role));
    }

    [Fact]
    public async Task Cancelling_during_a_tool_marks_it_and_the_remaining_calls_as_cancelled()
    {
        var replay = Replay(
            ToolCalls(Call("toolu_1", "echo", """{"text":"vorher"}"""), Call("toolu_2", "wait", "{}"), Call("toolu_3", "echo", """{"text":"nachher"}""")),
            Answer("Weiter nach dem Abbruch."));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var wait = new WaitTool(onStarted: cancellation.Cancel);
        var echo = new EchoTool();
        var loop = Loop(replay, echo, wait);

        var cancelled = await loop.RunAsync("los", cancellationToken: cancellation.Token);
        var next = await loop.RunAsync("mach weiter", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Cancelled, cancelled.Status);
        Assert.Equal(
            [
                new ToolResultBlock("toolu_1", "echo: vorher"),
                new ToolResultBlock("toolu_2", AgentLoop.CancelledResult, IsError: true),
                new ToolResultBlock("toolu_3", AgentLoop.CancelledResult, IsError: true),
            ],
            loop.Conversation.Messages[2].Content);
        Assert.Equal(1, echo.Calls);
        Assert.Equal(AgentRunStatus.Completed, next.Status);
        AssertEveryCallHasAResult(loop.Conversation);
    }

    [Fact]
    public async Task Model_errors_end_the_run_without_changing_the_history()
    {
        var model = new ScriptedModel(
            (_, _) => throw new HttpRequestException("overloaded"),
            (_, _) => Task.FromResult(Answer("ok")));
        var loop = Loop(model);

        var failed = await loop.RunAsync("los", cancellationToken: Token);
        var next = await loop.RunAsync("nochmal", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Error, failed.Status);
        Assert.Equal("overloaded", failed.Error);
        Assert.Equal(AgentRunStatus.Completed, next.Status);
    }

    [Fact]
    public async Task Counts_tokens_and_cost_per_run_and_per_session()
    {
        var first = ToolCalls(Call("toolu_1", "echo", """{"text":"a"}""")) with
        {
            Usage = [new ModelUsage(Model, new TokenUsage(1_000, 100, 0, 2_000))],
        };
        var second = Answer("ok") with { Usage = [new ModelUsage(Model, new TokenUsage(200, 50, 2_000, 1_100))] };
        var third = Answer("noch eins") with { Usage = [new ModelUsage(Model, new TokenUsage(10, 10, 3_300, 0))] };
        var turns = new List<decimal?>();
        var loop = Loop(Replay(first, second, third));

        var run = await loop.RunAsync("los", new RecordingObserver(turns), Token);
        await loop.RunAsync("und", cancellationToken: Token);

        var pricing = ModelPricing.Default;
        var expectedRun = pricing.Cost(Model, first.TotalUsage)!.Value + pricing.Cost(Model, second.TotalUsage)!.Value;
        Assert.Equal(new TokenUsage(1_200, 150, 2_000, 3_100), run.Usage);
        Assert.Equal(expectedRun, run.CostUsd);
        Assert.Equal(2, turns.Count);
        Assert.Equal(3, loop.Usage.ModelCalls);
        Assert.Equal(new TokenUsage(1_210, 160, 5_300, 3_100), loop.Usage.Tokens);
        Assert.Equal(expectedRun + pricing.Cost(Model, third.TotalUsage)!.Value, loop.Usage.CostUsd);
    }

    [Fact]
    public async Task A_notice_follows_the_next_user_message_as_one_system_message()
    {
        var replay = Replay(Answer("Erste."), Answer("Zweite."), Answer("Dritte."));
        var loop = Loop(replay);
        await loop.RunAsync("Eins", cancellationToken: Token);

        loop.Notify("Permission mode: plan.");
        loop.Notify("  Second notice.  ");
        await loop.RunAsync("Zwei", cancellationToken: Token);
        await loop.RunAsync("Drei", cancellationToken: Token);

        Assert.Equal(
            [ChatRole.User, ChatRole.Assistant, ChatRole.User, ChatRole.System],
            replay.Requests[1].Messages.Select(message => message.Role));
        Assert.Equal("Permission mode: plan.\n\nSecond notice.", Assert.IsType<TextBlock>(Assert.Single(replay.Requests[1].Messages[3].Content)).Text);
        Assert.Equal(
            [ChatRole.User, ChatRole.Assistant, ChatRole.User, ChatRole.System, ChatRole.Assistant, ChatRole.User],
            replay.Requests[2].Messages.Select(message => message.Role));
    }

    [Fact]
    public async Task A_notice_before_the_first_input_comes_after_it()
    {
        var replay = Replay(Answer("Ok."));
        var loop = Loop(replay);

        loop.Notify("Permission mode: auto.");
        await loop.RunAsync("Los", cancellationToken: Token);

        Assert.Equal([ChatRole.User, ChatRole.System], Assert.Single(replay.Requests).Messages.Select(message => message.Role));
    }

    [Fact]
    public async Task A_notice_leaves_system_prompt_tools_and_earlier_messages_unchanged()
    {
        var replay = Replay(ToolCalls(Call("toolu_1", "echo", """{"text":"a"}""")), Answer("Eins."), Answer("Zwei."));
        var loop = Loop(replay, new EchoTool());
        await loop.RunAsync("Eins", cancellationToken: Token);

        loop.Notify("Permission mode: default.");
        await loop.RunAsync("Zwei", cancellationToken: Token);

        var before = Serialize(replay.Requests[1]);
        var after = Serialize(replay.Requests[2]);
        Assert.Equal(before.System, after.System);
        Assert.Equal(before.Tools, after.Tools);
        Assert.Equal(before.Messages, after.Messages.Take(before.Messages.Count));
    }

    [Fact]
    public void A_notice_without_a_further_input_sends_nothing()
    {
        var replay = Replay();
        var loop = Loop(replay);

        loop.Notify("Permission mode: plan.");

        Assert.Empty(replay.Requests);
        Assert.Equal(0, loop.Conversation.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void An_empty_notice_is_refused(string text)
    {
        Assert.ThrowsAny<ArgumentException>(() => Loop(Replay()).Notify(text));
    }

    private static void AssertEveryCallHasAResult(Conversation conversation)
    {
        var calls = conversation.Messages.SelectMany(message => message.Content).OfType<ToolUseBlock>().Select(call => call.Id);
        var results = conversation.Messages.SelectMany(message => message.Content).OfType<ToolResultBlock>().Select(result => result.ToolUseId);
        Assert.Equal(calls, results);
    }

    private static ToolResultBlock ResultOf(ReplayModelClient replay, int request) =>
        Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[request].Messages[2].Content));

    private static (string System, string Tools, List<string> Messages) Serialize(ModelRequest request) => (
        request.System,
        JsonSerializer.Serialize(request.Tools, ModelJson.Options),
        request.Messages.Select(message => JsonSerializer.Serialize(message, ModelJson.Options)).ToList());

    private static AgentOptions Options() => new() { Model = Model, SystemPrompt = "System-Prompt" };

    private static AgentLoop Loop(IModelClient model, EchoTool? echo = null, WaitTool? wait = null, IToolCallGate? gate = null, AgentOptions? options = null) =>
        new(
            model,
            new ToolDispatcher([echo ?? new EchoTool(), new FailTool(), wait ?? new WaitTool()], gate ?? AllowAllGate.Instance),
            options ?? Options(),
            ModelPricing.Default);

    private static AgentLoop Loop(IModelClient model, EchoTool echo, IToolCallGate gate) => Loop(model, echo, null, gate);

    private static ReplayModelClient Replay(params ModelResponse[] responses) => new(new ReplayScript(responses));

    private static ModelResponse Answer(string text) => Response(StopReason.EndTurn, new TextBlock(text));

    private static ModelResponse ToolCalls(params ToolUseBlock[] calls) => Response(StopReason.ToolUse, calls);

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };

    private static ToolUseBlock Call(string id, string name, string input) => new(id, name, Json(input));

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private sealed class EchoTool : ITool
    {
        public int Calls { get; private set; }

        public ToolDefinition Definition { get; } = new(
            "echo",
            "Returns the text.",
            Json("""{"type":"object","properties":{"text":{"type":"string"},"mode":{"type":"string","enum":["plain","upper"]}},"required":["text"],"additionalProperties":false}"""));

        public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(ToolOutcome.Success($"echo: {input.GetProperty("text").GetString()}"));
        }
    }

    private sealed class FailTool : ITool
    {
        public ToolDefinition Definition { get; } = new("fail", "Always fails.", Json("""{"type":"object"}"""));

        public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken) =>
            throw new IOException("disk on fire");
    }

    private sealed class WaitTool(Action? onStarted = null) : ITool
    {
        public ToolDefinition Definition { get; } = new("wait", "Waits until cancelled.", Json("""{"type":"object"}"""));

        public async Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
        {
            onStarted?.Invoke();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return ToolOutcome.Success("unreachable");
        }
    }

    private sealed class DenyGate(string reason) : IToolCallGate
    {
        public List<string> Checked { get; } = [];

        public Task<GateDecision> CheckAsync(ToolUseBlock call, CancellationToken cancellationToken)
        {
            Checked.Add(call.Id);
            return Task.FromResult(GateDecision.Deny(reason));
        }
    }

    private sealed class ScriptedModel(params Func<ModelRequest, CancellationToken, Task<ModelResponse>>[] steps) : IModelClient
    {
        private int next;

        public Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default) =>
            steps[next++](request, cancellationToken);
    }

    private sealed class RecordingObserver(List<decimal?>? turns = null) : IAgentObserver
    {
        public List<string> ToolEvents { get; } = [];

        public void OnToolCallStarted(ToolUseBlock call) => ToolEvents.Add($"start:{call.Id}");

        public void OnToolCallFinished(ToolUseBlock call, ToolResultBlock result) => ToolEvents.Add($"end:{call.Id}");

        public void OnTurnCompleted(ModelResponse response, decimal? costUsd) => turns?.Add(costUsd);
    }
}
