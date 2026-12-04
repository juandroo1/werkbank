using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Sessions;
using Werkbank.Core.Tests.Llm.Anthropic;

namespace Werkbank.Core.Tests.Sessions;

public sealed class SessionStoreTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";
    private const string Workspace = "/work/repo";

    private readonly string directory = Path.Combine(Path.GetTempPath(), "werkbank-sessions-" + Guid.NewGuid().ToString("N"));

    public SessionStoreTests()
    {
        Store = new SessionStore(directory);
    }

    private SessionStore Store { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Records_whether_the_sandbox_has_network()
    {
        string withNetwork, without;
        using (var writer = Store.Create(LlmBackend.Replay, Workspace, Options(), Tools().Definitions, networkAllowed: true))
        {
            withNetwork = writer.SessionId;
        }

        using (var writer = Create())
        {
            without = writer.SessionId;
        }

        var line = File.ReadLines(Path.Combine(directory, withNetwork + ".jsonl")).First();
        Assert.Contains("\"network_allowed\":true", line, StringComparison.Ordinal);
        Assert.True(Store.Load(withNetwork).Header.NetworkAllowed);
        Assert.False(Store.Load(without).Header.NetworkAllowed);
    }

    [Fact]
    public void Records_the_sandbox_image_and_takes_a_given_session_id()
    {
        var sessionId = SessionId.New();
        using (var writer = Store.Create(LlmBackend.Replay, Workspace, Options(), Tools().Definitions, sandboxImage: "werkbank/sandbox-node:2", sessionId: sessionId))
        {
            Assert.Equal(sessionId, writer.SessionId);
        }

        Assert.Equal("werkbank/sandbox-node:2", Store.Load(sessionId).Header.SandboxImage);
        Assert.Throws<SessionException>(() => Store.Create(LlmBackend.Replay, Workspace, Options(), Tools().Definitions, sessionId: sessionId));
        Assert.Throws<ArgumentException>(() => Store.Create(LlmBackend.Replay, Workspace, Options(), Tools().Definitions, sessionId: "../escape"));
    }

    [Fact]
    public void Without_an_image_the_field_is_left_out()
    {
        string sessionId;
        using (var writer = Create())
        {
            sessionId = writer.SessionId;
        }

        Assert.DoesNotContain("sandbox_image", File.ReadLines(Path.Combine(directory, sessionId + ".jsonl")).First(), StringComparison.Ordinal);
        Assert.Null(Store.Load(sessionId).Header.SandboxImage);
    }

    [Fact]
    public void Older_transcripts_without_the_network_field_load_as_without_network()
    {
        string sessionId;
        using (var writer = Create())
        {
            sessionId = writer.SessionId;
        }

        var path = Path.Combine(directory, sessionId + ".jsonl");
        File.WriteAllText(path, File.ReadAllText(path).Replace(",\"network_allowed\":false", "", StringComparison.Ordinal));

        Assert.DoesNotContain("network_allowed", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.False(Store.Load(sessionId).Header.NetworkAllowed);
    }

    [Fact]
    public async Task Writes_every_event_and_reads_the_session_back()
    {
        var replay = Replay(ToolCalls(Call("toolu_1", """{"text":"a"}""")), Answer("Fertig."), Refusal());
        string sessionId;
        AgentLoop loop;
        using (var writer = Create())
        {
            sessionId = writer.SessionId;
            loop = Loop(replay, writer);
            await loop.RunAsync("Erste Eingabe", cancellationToken: Token);
            await loop.RunAsync("Zweite Eingabe", cancellationToken: Token);
        }

        var transcript = Store.Load(sessionId);

        Assert.Matches("^[0-9]{8}-[0-9]{6}-[0-9a-f]{6}$", sessionId);
        Assert.Equal(sessionId, transcript.Header.SessionId);
        Assert.Equal("System-Prompt\nmit zwei Zeilen und «Umlauten» äöü", transcript.Header.SystemPrompt);
        Assert.Equal(Model, transcript.Header.Model);
        Assert.Equal(Effort.XHigh, transcript.Header.Effort);
        Assert.Equal(LlmBackend.Replay, transcript.Header.Backend);
        Assert.Equal(Workspace, transcript.Header.Workspace);
        Assert.Equal(Json(Tools().Definitions), Json(transcript.Header.Tools));
        Assert.Equal(Json(loop.Conversation.Messages), Json(transcript.Messages));
        Assert.Equal(3, transcript.Responses.Count);
        Assert.Equal(loop.Usage.CostUsd, transcript.CostUsd);
        Assert.Equal(
            ["session_start", "message", "model_response", "tool_call", "message", "model_response", "run_end", "message", "model_response", "run_end"],
            EventTypes(sessionId));
        Assert.Contains("\"effort\":\"xhigh\"", File.ReadAllText(Store.PathOf(sessionId)), StringComparison.Ordinal);
        Assert.Contains("\"status\":\"refused\"", File.ReadAllText(Store.PathOf(sessionId)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resume_sends_the_saved_history_verbatim_and_the_notice_after_the_next_input()
    {
        var sessionId = await RunSessionAsync(Replay(ToolCalls(Call("toolu_1", """{"text":"a"}""")), Answer("Fertig.")), "Erste Eingabe");
        var saved = Store.Load(sessionId);
        var replay = Replay(Answer("Weiter."));

        var (transcript, writer) = Store.OpenForResume(sessionId);
        using (writer)
        {
            var loop = AgentLoop.Resume(transcript, writer, replay, Tools(), ModelPricing.Default, maxTurns: 10, maxCostUsd: null);
            var result = await loop.RunAsync("Mach weiter", cancellationToken: Token);
            Assert.Equal(AgentRunStatus.Completed, result.Status);
        }

        var request = Assert.Single(replay.Requests);
        Assert.Equal(saved.Header.SystemPrompt, request.System);
        Assert.Equal(Model, request.Model);
        Assert.Equal(Effort.XHigh, request.Effort);
        Assert.Equal(Json(saved.Messages), Json(request.Messages.Take(saved.Messages.Count)));
        Assert.Equal(
            [ChatMessage.User("Mach weiter"), ChatMessage.System(AgentLoop.ResumeNotice)],
            request.Messages.Skip(saved.Messages.Count).Select(Json).Select(json => JsonSerializer.Deserialize<ChatMessage>(json, ModelJson.Options)!),
            new MessageComparer());
        var reloaded = Store.Load(sessionId);
        Assert.Equal(saved.Messages.Count + 3, reloaded.Messages.Count);
        Assert.Contains("session_resumed", EventTypes(sessionId));
    }

    [Fact]
    public async Task Resume_counts_the_earlier_cost_towards_the_budget()
    {
        // 1'000'000 output tokens of Sonnet 5.5 cost 10 USD.
        var expensive = Answer("teuer") with { Usage = [new ModelUsage(Model, new TokenUsage(0, 1_000_000, 0, 0))] };
        var sessionId = await RunSessionAsync(Replay(expensive), "los");
        var replay = Replay(Answer("nie"));

        var (transcript, writer) = Store.OpenForResume(sessionId);
        using (writer)
        {
            var loop = AgentLoop.Resume(transcript, writer, replay, Tools(), ModelPricing.Default, maxTurns: 10, maxCostUsd: 5m);
            var result = await loop.RunAsync("weiter", cancellationToken: Token);

            Assert.Equal(AgentRunStatus.Budget, result.Status);
            Assert.Equal(10m, loop.Usage.CostUsd);
        }

        Assert.Empty(replay.Requests);
    }

    [Fact]
    public void Resume_gives_calls_without_a_result_the_result_interrupted()
    {
        string sessionId;
        using (var writer = Create())
        {
            sessionId = writer.SessionId;
            writer.Write(new MessageEvent(ChatMessage.User("los")));
            writer.Write(new ModelResponseEvent(ToolCalls(Call("toolu_1", """{"text":"a"}"""), Call("toolu_2", """{"text":"b"}""")), 0.01m, Appended: true));
        }

        var (transcript, resumed) = Store.OpenForResume(sessionId);
        using (resumed)
        {
            var loop = AgentLoop.Resume(transcript, resumed, Replay(), Tools(), ModelPricing.Default, maxTurns: 10, maxCostUsd: null);

            Assert.Equal(
                [
                    new ToolResultBlock("toolu_1", AgentLoop.InterruptedResult, IsError: true),
                    new ToolResultBlock("toolu_2", AgentLoop.InterruptedResult, IsError: true),
                ],
                loop.Conversation.Messages[2].Content);

            // The notice waits for the next input: a system message must follow a user message.
            Assert.Equal(3, loop.Conversation.Count);
        }

        Assert.Equal(3, Store.Load(sessionId).Messages.Count);
    }

    [Fact]
    public async Task Resume_refuses_other_tool_definitions()
    {
        var sessionId = await RunSessionAsync(Replay(Answer("ok")), "los");
        var changed = new ToolDispatcher([new EchoTool("Returns the text, now with a new description.")], AllowAllGate.Instance);

        var (transcript, writer) = Store.OpenForResume(sessionId);
        using (writer)
        {
            var exception = Assert.Throws<SessionException>(() =>
                AgentLoop.Resume(transcript, writer, Replay(), changed, ModelPricing.Default, maxTurns: 10, maxCostUsd: null));

            Assert.Contains("anderen Tool-Definitionen", exception.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Only_one_writer_per_session()
    {
        var sessionId = await RunSessionAsync(Replay(Answer("ok")), "los");
        var (_, first) = Store.OpenForResume(sessionId);
        using (first)
        {
            var exception = Assert.Throws<SessionException>(() => Store.OpenForResume(sessionId));

            Assert.Contains("bereits in einem anderen Werkbank-Prozess offen", exception.Message, StringComparison.Ordinal);
            Assert.Equal(sessionId, Store.Load(sessionId).Header.SessionId);
        }

        Store.OpenForResume(sessionId).Writer.Dispose();
    }

    [Theory]
    [InlineData("../20261203-142501-a1b2c3")]
    [InlineData("..\\..\\secrets")]
    [InlineData("")]
    [InlineData("20261203-142501-A1B2C3")]
    [InlineData("20261203-142501-a1b2c3.jsonl")]
    [InlineData("/etc/passwd")]
    public void Rejects_anything_that_is_not_a_session_id(string sessionId)
    {
        var exception = Assert.Throws<SessionException>(() => Store.Load(sessionId));

        Assert.Contains("keine gültige Session-ID", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_missing_session()
    {
        var exception = Assert.Throws<SessionException>(() => Store.Load("20261203-142501-a1b2c3"));

        Assert.Contains("nicht gefunden", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_an_unknown_format_version()
    {
        var sessionId = await RunSessionAsync(Replay(Answer("ok")), "los");
        var path = Store.PathOf(sessionId);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"format\":1", "\"format\":2", StringComparison.Ordinal));

        var exception = Assert.Throws<SessionException>(() => Store.Load(sessionId));

        Assert.Contains("Format 2", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_a_broken_line_in_the_middle()
    {
        var sessionId = await RunSessionAsync(Replay(Answer("ok")), "los");
        var path = Store.PathOf(sessionId);
        var lines = File.ReadAllLines(path);
        lines[1] = "{\"type\":\"message\",\"message\":";
        File.WriteAllText(path, string.Join("\n", lines) + "\n");

        var exception = Assert.Throws<SessionException>(() => Store.Load(sessionId));

        Assert.Contains("beschädigt (Zeile 2", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_last_line_cut_off_by_a_crash_is_ignored_and_dropped_on_resume()
    {
        var sessionId = await RunSessionAsync(Replay(Answer("ok")), "los");
        var path = Store.PathOf(sessionId);
        var complete = Store.Load(sessionId);
        File.AppendAllText(path, "{\"type\":\"message\",\"message\":{\"role\":\"us");

        Assert.Equal(complete.Messages.Count, Store.Load(sessionId).Messages.Count);
        var (_, writer) = Store.OpenForResume(sessionId);
        writer.Dispose();

        Assert.DoesNotContain("\"role\":\"us\"", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(complete.Messages.Count, Store.Load(sessionId).Messages.Count);
        Assert.Equal("session_resumed", EventTypes(sessionId)[^1]);
    }

    [Fact]
    public async Task Skips_event_types_it_does_not_know()
    {
        var sessionId = await RunSessionAsync(Replay(Answer("ok")), "los");
        File.AppendAllText(Store.PathOf(sessionId), "{\"type\":\"permission_decision\",\"time\":\"2026-12-03T10:00:00Z\",\"allowed\":true}\n");

        Assert.Equal(2, Store.Load(sessionId).Messages.Count);
    }

    [Fact]
    public async Task Record_creates_a_replay_that_plays_the_session_again()
    {
        var original = Replay(ToolCalls(Call("toolu_1", """{"text":"a"}""")), Answer("Fertig."), Refusal());
        var sessionId = await RunSessionAsync(original, "Erste Eingabe", "Zweite Eingabe");

        var script = ReplayScript.Parse(Store.Record(sessionId).ToJson(indented: true));
        var again = new AgentLoop(new ReplayModelClient(script), Tools(), Options(), ModelPricing.Default);
        await again.RunAsync("Erste Eingabe", cancellationToken: Token);
        await again.RunAsync("Zweite Eingabe", cancellationToken: Token);

        Assert.Equal(3, script.Responses.Count);
        Assert.Equal(StopReason.Refusal, script.Responses[2].StopReason);
        Assert.Equal(Json(Store.Load(sessionId).Messages), Json(again.Conversation.Messages));
    }

    [Fact]
    public async Task The_api_key_never_reaches_the_transcript()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("Hallo").End());
        using var client = api.CreateClient();

        var sessionId = await RunSessionAsync(client, "los");

        Assert.Single(api.Requests);
        Assert.DoesNotContain("sk-ant", File.ReadAllText(Store.PathOf(sessionId)), StringComparison.Ordinal);
    }

    [Fact]
    public void Session_ids_are_utc_time_plus_random_digits()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 12, 3, 14, 25, 1, TimeSpan.FromHours(1)));

        var first = SessionId.New(time);

        Assert.StartsWith("20261203-132501-", first, StringComparison.Ordinal);
        Assert.True(SessionId.IsValid(first));
        Assert.NotEqual(first, SessionId.New(time));
    }

    private async Task<string> RunSessionAsync(IModelClient model, params string[] inputs)
    {
        using var writer = Create();
        var loop = Loop(model, writer);
        foreach (var input in inputs)
        {
            await loop.RunAsync(input, cancellationToken: Token);
        }

        return writer.SessionId;
    }

    private TranscriptWriter Create() => Store.Create(LlmBackend.Replay, Workspace, Options(), Tools().Definitions);

    private List<string> EventTypes(string sessionId) =>
        [.. File.ReadAllLines(Store.PathOf(sessionId)).Select(line => JsonDocument.Parse(line).RootElement.GetProperty("type").GetString()!)];

    private static AgentLoop Loop(IModelClient model, TranscriptWriter writer) => new(model, Tools(), Options(), ModelPricing.Default, writer);

    private static AgentOptions Options() => new()
    {
        Model = Model,
        SystemPrompt = "System-Prompt\nmit zwei Zeilen und «Umlauten» äöü",
        Effort = Effort.XHigh,
    };

    private static ToolDispatcher Tools() => new([new EchoTool()], AllowAllGate.Instance);

    private static ReplayModelClient Replay(params ModelResponse[] responses) => new(new ReplayScript(responses));

    private static ModelResponse Answer(string text) => Response(StopReason.EndTurn, new TextBlock(text));

    private static ModelResponse Refusal() => Response(StopReason.Refusal, new TextBlock("Nein.")) with { StopDetails = new StopDetails("cyber", null) };

    private static ModelResponse ToolCalls(params ToolUseBlock[] calls) => Response(StopReason.ToolUse, [new ThinkingBlock("Ich rufe echo auf.", "c2ln"), .. calls]);

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };

    private static ToolUseBlock Call(string id, string input) => new(id, "echo", JsonDocument.Parse(input).RootElement.Clone());

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, ModelJson.Options);

    private sealed class EchoTool(string description = "Returns the text.") : ITool
    {
        public ToolDefinition Definition { get; } = new(
            "echo",
            description,
            JsonDocument.Parse("""{"type":"object","properties":{"text":{"type":"string"}},"required":["text"]}""").RootElement.Clone(),
            EagerInputStreaming: true);

        public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken) =>
            Task.FromResult(ToolOutcome.Success($"echo: {input.GetProperty("text").GetString()}"));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MessageComparer : IEqualityComparer<ChatMessage>
    {
        public bool Equals(ChatMessage? x, ChatMessage? y) => Json(x) == Json(y);

        public int GetHashCode(ChatMessage obj) => Json(obj).GetHashCode(StringComparison.Ordinal);
    }
}
