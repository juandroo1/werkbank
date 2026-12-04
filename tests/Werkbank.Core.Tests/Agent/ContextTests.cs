using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Sessions;

namespace Werkbank.Core.Tests.Agent;

/// <summary>Context management (spec AK-5.3, AK-5.4): truncation, append-only, compaction client/server/off.</summary>
public sealed class ContextTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";
    private const int Threshold = CompactionSettings.DefaultThresholdTokens;

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("werkbank-context-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => directory.Delete(recursive: true);

    [Theory]
    [InlineData(39_999, false)]
    [InlineData(40_000, false)]
    [InlineData(40_001, true)]
    public void Long_tool_results_are_cut_to_start_and_end(int length, bool cut)
    {
        var content = new string('a', length / 2) + new string('z', length - (length / 2));

        var result = AgentLoop.TruncateResult(content);

        if (!cut)
        {
            Assert.Same(content, result);
            return;
        }

        Assert.StartsWith(new string('a', 20_000) + "\n\n[… 1 characters cut. The result was too long; narrow the request", result, StringComparison.Ordinal);
        Assert.EndsWith("filter the command output.]\n\n" + new string('z', 20_000), result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cut_result_goes_into_the_history_once_and_stays_the_same()
    {
        var replay = Replay(
            ToolCalls(1_000, Call("toolu_1", "echo", Json(new { text = new string('x', 50_000) }))),
            ToolCalls(1_000, Call("toolu_2", "echo", Json(new { text = "kurz" }))),
            Answer(1_000, "Fertig."));

        await Loop(replay).RunAsync("Los", cancellationToken: Token);

        var first = Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[1].Messages[2].Content));
        Assert.Equal(40_000 + "\n\n[… 10000 characters cut. The result was too long; narrow the request, e.g. read a line range or filter the command output.]\n\n".Length, first.Content.Length);
        Assert.Equal(first, Assert.Single(replay.Requests[2].Messages[2].Content));
    }

    [Fact]
    public async Task A_long_session_is_append_only_request_by_request()
    {
        var responses = new List<ModelResponse>();
        for (var input = 0; input < 3; input++)
        {
            for (var round = 0; round < 7; round++)
            {
                responses.Add(ToolCalls(5_000, Call($"toolu_{input}_{round}", "echo", Json(new { text = $"Runde {round}" }))));
            }

            responses.Add(Answer(5_000, $"Antwort {input}."));
        }

        var replay = new ReplayModelClient(new ReplayScript(responses));
        var loop = Loop(replay);
        await loop.RunAsync("Erste Eingabe", cancellationToken: Token);
        loop.Notify("Permission mode: auto.");
        await loop.RunAsync("Zweite Eingabe", cancellationToken: Token);
        loop.Notify("Permission mode: plan.");
        await loop.RunAsync("Dritte Eingabe", cancellationToken: Token);

        Assert.Equal(24, replay.Requests.Count);
        for (var index = 1; index < replay.Requests.Count; index++)
        {
            Assert.Null(RequestHistory.CheckAppendOnly(replay.Requests[index - 1], replay.Requests[index]));
        }
    }

    [Fact]
    public void The_append_only_check_finds_every_change()
    {
        var request = new ModelRequest { Model = Model, System = "System", Messages = [ChatMessage.User("a"), Assistant("b")] };

        Assert.Null(RequestHistory.CheckAppendOnly(request, request with { Messages = [.. request.Messages, ChatMessage.User("c")] }));
        Assert.Equal("The system prompt changed.", RequestHistory.CheckAppendOnly(request, request with { System = "Anders" }));
        Assert.Equal("The tool list changed.", RequestHistory.CheckAppendOnly(request, request with { Tools = Tools().Definitions }));
        Assert.Equal("Message 2 changed.", RequestHistory.CheckAppendOnly(request, request with { Messages = [ChatMessage.User("a"), Assistant("B")] }));
        Assert.Equal("The history shrank from 2 to 1 messages.", RequestHistory.CheckAppendOnly(request, request with { Messages = [ChatMessage.User("a")] }));
    }

    [Theory]
    [InlineData(100_000, 40_000, 9_999, false)]
    [InlineData(100_000, 40_000, 10_000, true)]
    [InlineData(1_000, 149_000, 0, true)]
    public async Task The_threshold_counts_input_and_both_cache_kinds(long input, long cacheRead, long cacheWrite, bool compacts)
    {
        var responses = new List<ModelResponse> { Answer(new TokenUsage(input, 100, cacheRead, cacheWrite), "Erste.") };
        if (compacts)
        {
            responses.Add(Answer(2_000, "## Goal\nTest."));
        }

        responses.Add(Answer(2_000, "Zweite."));
        var replay = Replay([.. responses]);
        var loop = Loop(replay);

        await loop.RunAsync("Eins", cancellationToken: Token);
        var second = await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, second.Status);
        Assert.Equal(compacts ? 1 : 0, second.Compactions);
        Assert.Equal(compacts ? 3 : 2, replay.Requests.Count);
    }

    [Fact]
    public async Task Only_the_last_attempt_counts_after_a_fallback()
    {
        var fallback = Answer(1_000, "Erste.") with
        {
            Usage = [new ModelUsage(Model, new TokenUsage(200_000, 10, 0, 0)), new ModelUsage("claude-sonnet-5", new TokenUsage(1_000, 10, 0, 0))],
        };
        var replay = Replay(fallback, Answer(1_000, "Zweite."));
        var loop = Loop(replay);

        await loop.RunAsync("Eins", cancellationToken: Token);
        await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal(0, loop.Compactions);
    }

    [Fact]
    public async Task Before_an_input_the_summary_replaces_the_history()
    {
        var replay = Replay(
            ToolCalls(1_000, Call("toolu_1", "echo", Json(new { text = "a" }))),
            Answer(Threshold, "Erste."),
            Answer(3_000, "## Goal\nFix the bug."),
            Answer(2_000, "Zweite."));
        var loop = Loop(replay, Options() with { TodoState = () => "[>] Fix the bug" });

        await loop.RunAsync("Eins", cancellationToken: Token);
        var second = await loop.RunAsync("Zwei", cancellationToken: Token);

        var fork = replay.Requests[2];
        var previous = replay.Requests[1];
        Assert.Null(RequestHistory.CheckAppendOnly(previous, fork));
        Assert.Equal(ChatMessage.User(AgentLoop.CompactPrompt).Content, fork.Messages[^1].Content);
        Assert.Equal(previous.Messages.Count + 2, fork.Messages.Count);

        var after = replay.Requests[3].Messages;
        Assert.Equal(2, after.Count);
        Assert.Equal(
            "This session was compacted to save context. The earlier conversation is replaced by this summary:\n\n<summary>\n## Goal\nFix the bug.\n</summary>\n\nCurrent todo list:\n[>] Fix the bug\n\nContinue the work from here.",
            Text(after[0]));
        Assert.Equal("Zwei", Text(after[1]));
        Assert.Equal((AgentRunStatus.Completed, 1, 1), (second.Status, second.Compactions, second.Turns));
        Assert.Equal(1, loop.Compactions);
    }

    [Fact]
    public async Task Between_tool_rounds_the_summary_replaces_the_history_and_the_run_goes_on()
    {
        var replay = Replay(
            ToolCalls(Threshold, Call("toolu_1", "echo", Json(new { text = "a" }))),
            Answer(3_000, "## Goal\nWeiter."),
            Answer(2_000, "Fertig."));
        var loop = Loop(replay);
        loop.Notify("Permission mode: auto.");

        var run = await loop.RunAsync("Los", cancellationToken: Token);

        Assert.Equal((AgentRunStatus.Completed, "Fertig.", 1), (run.Status, run.FinalText, run.Compactions));
        var fork = replay.Requests[1].Messages;
        Assert.Equal([ChatRole.User, ChatRole.System, ChatRole.Assistant, ChatRole.User, ChatRole.User], fork.Select(message => message.Role));
        Assert.IsType<ToolResultBlock>(Assert.Single(fork[3].Content));
        Assert.StartsWith("This session was compacted", Text(Assert.Single(replay.Requests[2].Messages)), StringComparison.Ordinal);
        Assert.DoesNotContain("Current todo list", Text(replay.Requests[2].Messages[0]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_notice_waits_while_the_summary_is_written()
    {
        var replay = Replay(
            Answer(Threshold, "Erste."),
            Answer(3_000, "## Goal\nX."),
            Answer(2_000, "Zweite."));
        var loop = Loop(replay);
        await loop.RunAsync("Eins", cancellationToken: Token);

        loop.Notify("Permission mode: plan.");
        await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.DoesNotContain(replay.Requests[1].Messages, message => message.Role == ChatRole.System);
        Assert.Equal([ChatRole.User, ChatRole.User, ChatRole.System], replay.Requests[2].Messages.Select(message => message.Role));
    }

    public static TheoryData<ModelResponse, string> FailedSummaries() => new()
    {
        { Response(StopReason.Refusal, new TokenUsage(3_000, 0, 0, 0)), "Die Kompaktierung ist fehlgeschlagen: keine Zusammenfassung (Stop-Grund Refusal)." },
        { Response(StopReason.ToolUse, new TokenUsage(3_000, 10, 0, 0), Call("toolu_9", "echo", Json(new { text = "x" }))), "Die Kompaktierung ist fehlgeschlagen: keine Zusammenfassung (Stop-Grund ToolUse)." },
        { Answer(3_000, "   "), "Die Kompaktierung ist fehlgeschlagen: keine Zusammenfassung (Stop-Grund EndTurn)." },
    };

    [Theory]
    [MemberData(nameof(FailedSummaries))]
    public async Task Without_a_summary_the_run_stops_with_context_limit(ModelResponse summary, string error)
    {
        var replay = Replay(Answer(Threshold, "Erste."), summary);
        var loop = Loop(replay);
        await loop.RunAsync("Eins", cancellationToken: Token);

        var run = await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal((AgentRunStatus.ContextLimit, error), (run.Status, run.Error));
        Assert.Equal(2, loop.Conversation.Count);
        Assert.Equal(0, loop.Compactions);
    }

    [Fact]
    public async Task A_failing_summary_request_stops_with_context_limit()
    {
        var replay = Replay(Answer(Threshold, "Erste."));
        var loop = Loop(replay);
        await loop.RunAsync("Eins", cancellationToken: Token);

        var run = await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.ContextLimit, run.Status);
        Assert.StartsWith("Die Kompaktierung ist fehlgeschlagen: Replay erschöpft", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_summary_costs_count_towards_the_session()
    {
        var replay = Replay(Answer(Threshold, "Erste."), Answer(3_000, "## Goal\nX."), Answer(2_000, "Zweite."));
        var loop = Loop(replay);

        await loop.RunAsync("Eins", cancellationToken: Token);
        var second = await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal(3, loop.Usage.ModelCalls);
        Assert.Equal(new TokenUsage(5_000, 200, 0, 0), second.Usage);
    }

    [Fact]
    public async Task With_compaction_off_the_run_stops_before_the_input()
    {
        var replay = Replay(Answer(Threshold, "Erste."));
        var loop = Loop(replay, Options() with { Compaction = new CompactionSettings(CompactionMode.Off, Threshold) });
        await loop.RunAsync("Eins", cancellationToken: Token);

        var run = await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.ContextLimit, run.Status);
        Assert.Equal("Der Kontext hat 150000 Tokens erreicht (Schwellwert 150000); die Kompaktierung ist aus.", run.Error);
        Assert.Single(replay.Requests);
        Assert.Equal(2, loop.Conversation.Count);
    }

    [Fact]
    public async Task With_compaction_off_a_long_run_stops_between_tool_rounds()
    {
        var replay = Replay(ToolCalls(Threshold, Call("toolu_1", "echo", Json(new { text = "a" }))));
        var loop = Loop(replay, Options() with { Compaction = new CompactionSettings(CompactionMode.Off, Threshold) });

        var run = await loop.RunAsync("Los", cancellationToken: Token);

        Assert.Equal((AgentRunStatus.ContextLimit, 1), (run.Status, run.ToolCalls));
    }

    [Fact]
    public async Task Server_compaction_is_left_to_the_api_and_counted()
    {
        var compaction = new OpaqueBlock(JsonDocument.Parse("""{"type":"compaction","content":"## Goal\nX."}""").RootElement.Clone());
        var replay = Replay(
            Answer(Threshold + 10_000, "Erste."),
            Response(StopReason.EndTurn, new TokenUsage(2_000, 50, 0, 0), compaction, new TextBlock("Zweite.")));
        var loop = Loop(replay, Options() with { Compaction = new CompactionSettings(CompactionMode.Server, 60_000) });

        await loop.RunAsync("Eins", cancellationToken: Token);
        var second = await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.All(replay.Requests, request => Assert.Equal(new ServerCompaction(60_000, AgentLoop.CompactPrompt), request.ServerCompaction));
        Assert.Equal(2, replay.Requests.Count);
        Assert.Equal(1, second.Compactions);
        Assert.Null(RequestHistory.CheckAppendOnly(replay.Requests[0], replay.Requests[1]));
        Assert.Contains(compaction, loop.Conversation.Messages[^1].Content);
    }

    [Theory]
    [InlineData(CompactionMode.Client)]
    [InlineData(CompactionMode.Off)]
    public async Task Compact_on_request_works_below_the_threshold(CompactionMode mode)
    {
        var replay = Replay(Answer(1_000, "Erste."), Answer(500, "## Goal\nX."), Answer(800, "Zweite."));
        var loop = Loop(replay, Options() with { Compaction = new CompactionSettings(mode, Threshold) });
        await loop.RunAsync("Eins", cancellationToken: Token);

        var compacted = await loop.CompactAsync(cancellationToken: Token);
        await loop.RunAsync("Zwei", cancellationToken: Token);

        Assert.Equal((AgentRunStatus.Completed, 1), (compacted.Status, compacted.Compactions));
        Assert.Equal(AgentLoop.CompactPrompt, Text(replay.Requests[1].Messages[^1]));
        Assert.Equal(2, replay.Requests[2].Messages.Count);
        Assert.Equal(1, loop.Compactions);
    }

    [Fact]
    public async Task Compact_on_request_does_nothing_with_an_empty_history_and_refuses_mode_server()
    {
        var replay = Replay();

        var empty = await Loop(replay).CompactAsync(cancellationToken: Token);
        var server = Loop(replay, Options() with { Compaction = new CompactionSettings(CompactionMode.Server, 60_000) });

        Assert.Equal((AgentRunStatus.Completed, 0), (empty.Status, empty.Compactions));
        Assert.Empty(replay.Requests);
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.CompactAsync(cancellationToken: Token));
    }

    [Fact]
    public void The_compaction_prompt_comes_from_the_prompts_folder()
    {
        Assert.StartsWith("Write a summary of this session so far", AgentLoop.CompactPrompt, StringComparison.Ordinal);
        Assert.Contains("## Open todos", AgentLoop.CompactPrompt, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", AgentLoop.CompactPrompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_transcript_starts_the_history_anew_and_resume_continues_from_the_summary()
    {
        var store = new SessionStore(directory.FullName);
        string sessionId;
        using (var writer = store.Create(LlmBackend.Replay, "/workspace", Options(), Tools().Definitions))
        {
            sessionId = writer.SessionId;
            var loop = new AgentLoop(
                Replay(Answer(Threshold, "Erste."), Answer(3_000, "## Goal\nX."), Answer(2_000, "Zweite.")),
                Tools(), Options(), ModelPricing.Default, writer);
            await loop.RunAsync("Eins", cancellationToken: Token);
            var second = await loop.RunAsync("Zwei", cancellationToken: Token);
            Assert.Equal(1, second.Compactions);
        }

        var saved = store.Load(sessionId);
        Assert.Equal(3, saved.Messages.Count);
        Assert.StartsWith("This session was compacted", Text(saved.Messages[0]), StringComparison.Ordinal);
        Assert.Equal(2_000, saved.ContextTokens);
        var lines = File.ReadAllLines(store.PathOf(sessionId));
        Assert.Contains(lines, line => line.Contains("\"type\":\"compaction\"", StringComparison.Ordinal) && line.Contains("\"tokens_before\":150000", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("\"compaction\":true", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("\"compactions\":1", StringComparison.Ordinal));

        var replay = Replay(Answer(1_000, "Dritte."));
        var (transcript, resumed) = store.OpenForResume(sessionId);
        using (resumed)
        {
            var loop = AgentLoop.Resume(transcript, resumed, replay, Tools(), ModelPricing.Default, maxTurns: 10, maxCostUsd: null);
            await loop.RunAsync("Drei", cancellationToken: Token);
        }

        var request = Assert.Single(replay.Requests);
        Assert.Equal(saved.Messages.Select(message => Json(message)), request.Messages.Take(3).Select(message => Json(message)));
    }

    [Fact]
    public async Task Resume_compacts_when_the_saved_context_is_over_the_threshold()
    {
        var store = new SessionStore(directory.FullName);
        string sessionId;
        using (var writer = store.Create(LlmBackend.Replay, "/workspace", Options(), Tools().Definitions))
        {
            sessionId = writer.SessionId;
            await new AgentLoop(Replay(Answer(Threshold, "Erste.")), Tools(), Options(), ModelPricing.Default, writer).RunAsync("Eins", cancellationToken: Token);
        }

        var replay = Replay(Answer(3_000, "## Goal\nX."), Answer(1_000, "Zweite."));
        var (transcript, resumed) = store.OpenForResume(sessionId);
        using (resumed)
        {
            var loop = AgentLoop.Resume(transcript, resumed, replay, Tools(), ModelPricing.Default, maxTurns: 10, maxCostUsd: null);
            var run = await loop.RunAsync("Zwei", cancellationToken: Token);
            Assert.Equal(1, run.Compactions);
        }

        Assert.Equal(AgentLoop.CompactPrompt, Text(replay.Requests[0].Messages[^1]));
    }

    private static AgentOptions Options() => new() { Model = Model, SystemPrompt = "System-Prompt" };

    private static ToolDispatcher Tools() => new([new EchoTool()], AllowAllGate.Instance);

    private static AgentLoop Loop(IModelClient model, AgentOptions? options = null) =>
        new(model, Tools(), options ?? Options(), ModelPricing.Default);

    private static ReplayModelClient Replay(params ModelResponse[] responses) => new(new ReplayScript(responses));

    private static ModelResponse Answer(long inputTokens, string text) => Answer(new TokenUsage(inputTokens, 100, 0, 0), text);

    private static ModelResponse Answer(TokenUsage usage, string text) => Response(StopReason.EndTurn, usage, new TextBlock(text));

    private static ModelResponse ToolCalls(long inputTokens, params ToolUseBlock[] calls) =>
        Response(StopReason.ToolUse, new TokenUsage(inputTokens, 100, 0, 0), calls);

    private static ModelResponse Response(StopReason reason, TokenUsage usage, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, usage)],
    };

    private static ChatMessage Assistant(string text) => new(ChatRole.Assistant, [new TextBlock(text)]);

    private static ToolUseBlock Call(string id, string name, string input) => new(id, name, JsonDocument.Parse(input).RootElement.Clone());

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, ModelJson.Options);

    private static string Text(ChatMessage message) => Assert.IsType<TextBlock>(Assert.Single(message.Content)).Text;

    private sealed class EchoTool : ITool
    {
        public ToolDefinition Definition { get; } = new(
            "echo",
            "Returns the text.",
            JsonDocument.Parse("""{"type":"object","properties":{"text":{"type":"string"}},"required":["text"],"additionalProperties":false}""").RootElement.Clone());

        public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken) =>
            Task.FromResult(ToolOutcome.Success(input.GetProperty("text").GetString()!));
    }
}
