using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Anthropic;

namespace Werkbank.Core.Tests.Llm.Anthropic;

public class AnthropicModelClientTests
{
    private static readonly JsonElement Schema = JsonDocument.Parse(
        """{"type":"object","properties":{"path":{"type":"string"}},"required":["path"]}""").RootElement.Clone();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accumulates_thinking_with_signature_and_text()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start()
            .Thinking("Ich lese zuerst die Datei.", "sig-abc==")
            .Ping()
            .Text("Hallo", " Welt")
            .End());
        var observer = new RecordingObserver();
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), observer, Token);

        Assert.Equal(StopReason.EndTurn, response.StopReason);
        Assert.Equal("claude-sonnet-5-5", response.Model);
        Assert.Equal(
            [new ThinkingBlock("Ich lese zuerst die Datei.", "sig-abc=="), new TextBlock("Hallo Welt")],
            response.Content);
        Assert.Equal(["Hallo", " Welt"], observer.Text);
        Assert.Equal(["Ich lese zuerst die Datei."], observer.Thinking);
    }

    [Fact]
    public async Task Assembles_tool_input_from_json_deltas()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start()
            .ToolUse("toolu_1", "read_file", "{\"pa", "th\": \"src/Pro", "gram.cs\"}")
            .ToolUse("toolu_2", "list_files")
            .End("tool_use"));
        var observer = new RecordingObserver();
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), observer, Token);

        Assert.Equal(StopReason.ToolUse, response.StopReason);
        var calls = response.ToolUses.ToList();
        Assert.Equal(2, calls.Count);
        Assert.True(calls[0].HasValidInput);
        Assert.Equal("src/Program.cs", calls[0].Input.GetProperty("path").GetString());
        Assert.Equal("{}", calls[1].Input.GetRawText());
        Assert.Equal(["toolu_1:read_file", "toolu_2:list_files"], observer.ToolUses);
    }

    [Fact]
    public async Task Reports_usage_with_cache_tokens()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start(inputTokens: 12, cacheRead: 4_000, cacheWrite: 300)
            .Text("ok")
            .End(outputTokens: 77));
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), cancellationToken: Token);

        Assert.Equal([new ModelUsage("claude-sonnet-5-5", new TokenUsage(12, 77, 4_000, 300))], response.Usage);
        Assert.Equal(4_312, response.TotalUsage.ContextTokens);
    }

    [Fact]
    public async Task Invalid_tool_json_is_marked_and_not_executable()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start()
            .ToolUse("toolu_1", "write_file", "{\"path\": \"a.txt\", \"content\": \"unescaped \" quote\"}")
            .End("tool_use"));
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), cancellationToken: Token);

        var call = Assert.Single(response.ToolUses);
        Assert.False(call.HasValidInput);
        Assert.StartsWith("The tool input is not valid JSON", call.InputError, StringComparison.Ordinal);
        Assert.Equal("{}", call.Input.GetRawText());
    }

    [Fact]
    public async Task Tool_input_cut_off_at_max_tokens_is_never_complete()
    {
        var api = new FakeAnthropicApi()
            .Stream(SseScript.Start().Text("Ich schreibe die Datei.").UnfinishedToolUse("toolu_1", "write_file", "{\"path\": \"a.txt\", \"content\": \"abc").End("max_tokens"))
            .Stream(SseScript.Start().ToolUse("toolu_2", "write_file", "{\"path\": \"a.txt\"}").End("max_tokens"));
        using var client = api.CreateClient();

        var unfinished = await client.SendAsync(Request(), cancellationToken: Token);
        var parsedButCut = await client.SendAsync(Request(), cancellationToken: Token);

        Assert.Equal(StopReason.MaxTokens, unfinished.StopReason);
        Assert.False(Assert.Single(unfinished.ToolUses).HasValidInput);
        Assert.Contains("max_tokens", Assert.Single(parsedButCut.ToolUses).InputError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refusal_carries_category_and_explanation()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start()
            .End("refusal", stopDetails: new JsonObject { ["type"] = "refusal", ["category"] = "cyber", ["explanation"] = "Declined." }));
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), cancellationToken: Token);

        Assert.Equal(StopReason.Refusal, response.StopReason);
        Assert.Equal(new StopDetails("cyber", "Declined."), response.StopDetails);
        Assert.Empty(response.Content);
    }

    [Fact]
    public async Task After_a_fallback_drops_thinking_and_tool_calls_of_the_declined_attempt()
    {
        var fallback = new JsonObject
        {
            ["type"] = "fallback",
            ["from"] = new JsonObject { ["model"] = "claude-sonnet-5-5" },
            ["to"] = new JsonObject { ["model"] = "claude-sonnet-5" },
        };
        var iterations = new JsonArray(
            new JsonObject { ["type"] = "message", ["model"] = "claude-sonnet-5-5", ["input_tokens"] = 100, ["output_tokens"] = 20 },
            new JsonObject { ["type"] = "fallback_message", ["model"] = "claude-sonnet-5", ["input_tokens"] = 100, ["output_tokens"] = 40 });
        var api = new FakeAnthropicApi().Stream(SseScript.Start()
            .Thinking("declined thinking", "sig-1")
            .Text("Teil vor dem Wechsel")
            .ToolUse("toolu_x", "read_file", "{\"path\":\"a\"}")
            .Raw(fallback)
            .Text("Antwort des Ersatzmodells")
            .End(iterations: iterations));
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request() with { RefusalFallback = true }, cancellationToken: Token);

        Assert.Collection(
            response.Content,
            block => Assert.Equal(new TextBlock("Teil vor dem Wechsel"), block),
            block => Assert.Equal("fallback", Assert.IsType<OpaqueBlock>(block).BlockType),
            block => Assert.Equal(new TextBlock("Antwort des Ersatzmodells"), block));
        Assert.Equal(
            [
                new ModelUsage("claude-sonnet-5-5", new TokenUsage(100, 20, 0, 0)),
                new ModelUsage("claude-sonnet-5", new TokenUsage(100, 40, 0, 0)),
            ],
            response.Usage);
    }

    [Fact]
    public async Task Sends_the_request_in_wire_format()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();
        var request = Request() with
        {
            Effort = Effort.XHigh,
            Tools =
            [
                new ToolDefinition("read_file", "Liest eine Datei.", Schema),
                new ToolDefinition("write_file", "Schreibt eine Datei.", Schema, EagerInputStreaming: true),
            ],
            Messages =
            [
                ChatMessage.User("Lies Program.cs"),
                new ChatMessage(ChatRole.Assistant,
                [
                    new ThinkingBlock("denke", "sig/+=="),
                    new ToolUseBlock("toolu_1", "read_file", JsonDocument.Parse("""{"path":"Program.cs"}""").RootElement.Clone()),
                ]),
                new ChatMessage(ChatRole.User, [new ToolResultBlock("toolu_1", "Datei nicht gefunden", IsError: true)]),
                ChatMessage.System("Modus gewechselt: plan"),
            ],
        };

        await client.SendAsync(request, cancellationToken: Token);

        var sent = Assert.Single(api.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://api.anthropic.com/v1/messages", sent.Uri.GetLeftPart(UriPartial.Path));
        // SDK 13.x sends the API key as a bearer token (ClientOptions.ApiKey).
        Assert.Equal("Bearer sk-ant-test-key", sent.Headers["authorization"]);
        Assert.DoesNotContain("anthropic-beta", sent.Headers.Keys);

        var body = sent.Json;
        Assert.Equal("claude-sonnet-5-5", (string?)body["model"]);
        Assert.Equal(64_000, (int?)body["max_tokens"]);
        Assert.True((bool?)body["stream"]);
        Assert.Equal("""[{"type":"text","text":"Du bist Werkbank.","cache_control":{"type":"ephemeral"}}]""", body["system"]!.ToJsonString());
        Assert.Equal("""{"type":"ephemeral"}""", body["cache_control"]!.ToJsonString());
        Assert.Null(body["context_management"]);
        Assert.Equal("""{"type":"adaptive","display":"summarized"}""", body["thinking"]!.ToJsonString());
        Assert.Equal("""{"effort":"xhigh"}""", body["output_config"]!.ToJsonString());
        Assert.Null(body["fallbacks"]);

        var tools = body["tools"]!.AsArray();
        Assert.Null(tools[0]!["eager_input_streaming"]);
        Assert.True((bool?)tools[1]!["eager_input_streaming"]);
        Assert.Equal(Schema.GetRawText(), tools[1]!["input_schema"]!.ToJsonString());

        var messages = body["messages"]!.AsArray();
        AssertJson(
            """{"role":"assistant","content":[{"type":"thinking","thinking":"denke","signature":"sig/+=="},{"type":"tool_use","id":"toolu_1","name":"read_file","input":{"path":"Program.cs"}}]}""",
            messages[1]);
        AssertJson(
            """{"role":"user","content":[{"type":"tool_result","tool_use_id":"toolu_1","content":"Datei nicht gefunden","is_error":true}]}""",
            messages[2]);
        AssertJson("""{"role":"system","content":"Modus gewechselt: plan"}""", messages[3]);
    }

    [Fact]
    public async Task Refusal_fallback_adds_the_beta_header_and_default_fallbacks()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        await client.SendAsync(Request() with { RefusalFallback = true }, cancellationToken: Token);

        var sent = Assert.Single(api.Requests);
        Assert.Equal(RequestBuilder.FallbackBeta, sent.Headers["anthropic-beta"]);
        Assert.Equal("default", (string?)sent.Json["fallbacks"]);
    }

    [Fact]
    public async Task Server_compaction_adds_the_beta_header_and_the_edit()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        await client.SendAsync(Request() with { ServerCompaction = new ServerCompaction(60_000, "Summarize.") }, cancellationToken: Token);

        var sent = Assert.Single(api.Requests);
        Assert.Equal(RequestBuilder.CompactionBeta, sent.Headers["anthropic-beta"]);
        AssertJson(
            """{"edits":[{"type":"compact_20260112","trigger":{"type":"input_tokens","value":60000},"instructions":"Summarize."}]}""",
            sent.Json["context_management"]);
    }

    [Fact]
    public async Task Both_betas_go_together()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        await client.SendAsync(Request() with { RefusalFallback = true, ServerCompaction = new ServerCompaction(60_000, "x") }, cancellationToken: Token);

        Assert.Equal(
            [RequestBuilder.FallbackBeta, RequestBuilder.CompactionBeta],
            Assert.Single(api.Requests).Headers["anthropic-beta"].Split(',').Select(beta => beta.Trim()));
    }

    [Fact]
    public async Task A_compaction_block_is_assembled_from_its_delta_and_goes_back_unchanged()
    {
        var iterations = new JsonArray(
            new JsonObject { ["type"] = "compaction", ["input_tokens"] = 160_000, ["output_tokens"] = 900 },
            new JsonObject { ["type"] = "message", ["input_tokens"] = 1_200, ["output_tokens"] = 50, ["cache_read_input_tokens"] = 300 });
        var api = new FakeAnthropicApi()
            .Stream(SseScript.Start()
                .Raw(
                    new JsonObject { ["type"] = "compaction", ["content"] = "" },
                    new JsonObject { ["type"] = "compaction_delta", ["content"] = "## Goal\nFix the test." })
                .Text("Weiter.")
                .End(iterations: iterations))
            .Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        var first = await client.SendAsync(Request() with { ServerCompaction = new ServerCompaction(150_000, "x") }, cancellationToken: Token);
        await client.SendAsync(Request() with { Messages = [ChatMessage.User("Hallo"), first.ToMessage(), ChatMessage.User("Und?")] }, cancellationToken: Token);

        Assert.Equal(1, first.ServerCompactions);
        Assert.Equal(1_500, first.ContextTokens);
        Assert.Equal(new TokenUsage(161_200, 950, 300, 0), first.TotalUsage);
        AssertJson(
            """{"type":"compaction","content":"## Goal\nFix the test."}""",
            api.Requests[1].Json["messages"]![1]!["content"]![0]);
    }

    [Fact]
    public async Task Received_blocks_go_back_unchanged()
    {
        var api = new FakeAnthropicApi()
            .Stream(SseScript.Start()
                .Thinking("Ü-Umlaute \"und\" Zeichen \\ /", "EqoBCkgIAhABGAIiQL+/=")
                .Raw(new JsonObject { ["type"] = "future_block", ["payload"] = new JsonObject { ["x"] = 1 } })
                .ToolUse("toolu_1", "read_file", "{\"path\":\"ä/ö.cs\"}")
                .End("tool_use"))
            .Stream(SseScript.Start().Text("fertig").End());
        using var client = api.CreateClient();

        var first = await client.SendAsync(Request(), cancellationToken: Token);
        await client.SendAsync(
            Request() with
            {
                Messages = [ChatMessage.User("Hallo"), first.ToMessage(), new ChatMessage(ChatRole.User, [new ToolResultBlock("toolu_1", "inhalt")])],
            },
            cancellationToken: Token);

        var echoed = api.Requests[1].Json["messages"]![1]!["content"]!.AsArray();
        Assert.Equal("Ü-Umlaute \"und\" Zeichen \\ /", (string?)echoed[0]!["thinking"]);
        Assert.Equal("EqoBCkgIAhABGAIiQL+/=", (string?)echoed[0]!["signature"]);
        AssertJson("""{"type":"future_block","payload":{"x":1}}""", echoed[1]);
        Assert.Equal("ä/ö.cs", (string?)echoed[2]!["input"]!["path"]);
    }

    [Fact]
    public async Task A_broken_stream_is_discarded_and_sent_again()
    {
        var full = SseScript.Start().Text("Teil", "antwort").End();
        var api = new FakeAnthropicApi()
            .BrokenStream(full, keepEvents: 3)
            .Stream(SseScript.Start().Text("Neue Antwort").End());
        var observer = new RecordingObserver();
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), observer, Token);

        Assert.Equal([new TextBlock("Neue Antwort")], response.Content);
        Assert.Equal(2, api.Requests.Count);
        Assert.Equal(api.Requests[0].Body, api.Requests[1].Body);
        Assert.Equal([1], observer.Retries);
    }

    [Fact]
    public async Task An_error_event_mid_stream_is_retried()
    {
        var api = new FakeAnthropicApi()
            .Stream(SseScript.Start().Text("Teil").ErrorEvent("overloaded_error", "Overloaded"))
            .Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), cancellationToken: Token);

        Assert.Equal([new TextBlock("ok")], response.Content);
        Assert.Equal(2, api.Requests.Count);
    }

    [Fact]
    public async Task Gives_up_after_two_retries()
    {
        var broken = SseScript.Start().Text("Teil").End();
        var api = new FakeAnthropicApi()
            .BrokenStream(broken, keepEvents: 2)
            .BrokenStream(broken, keepEvents: 2)
            .BrokenStream(broken, keepEvents: 2);
        using var client = api.CreateClient();

        await Assert.ThrowsAnyAsync<Exception>(() => client.SendAsync(Request(), cancellationToken: Token));

        Assert.Equal(3, api.Requests.Count);
    }

    [Fact]
    public async Task A_stream_ending_without_message_stop_is_retried()
    {
        var api = new FakeAnthropicApi()
            .Stream(SseScript.Start().Text("abgeschnitten"))
            .Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        var response = await client.SendAsync(Request(), cancellationToken: Token);

        Assert.Equal([new TextBlock("ok")], response.Content);
    }

    [Fact]
    public async Task Client_errors_are_not_retried()
    {
        var api = new FakeAnthropicApi().Error(HttpStatusCode.BadRequest, "invalid_request_error", "messages: bad");
        using var client = api.CreateClient();

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => client.SendAsync(Request(), cancellationToken: Token));

        Assert.IsNotType<StreamInterruptedException>(exception);
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Cancellation_stops_without_retry()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("a", "b", "c").End());
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var observer = new RecordingObserver { OnText = cancellation.Cancel };
        using var client = api.CreateClient();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(Request(), observer, cancellation.Token));

        Assert.Single(api.Requests);
        Assert.Empty(observer.Retries);
    }

    private static void AssertJson(string expected, JsonNode? actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Erwartet {expected}, erhalten {actual?.ToJsonString()}");

    [Fact]
    public async Task Without_prompt_caching_no_cache_breakpoint_is_sent()
    {
        var api = new FakeAnthropicApi().Stream(SseScript.Start().Text("ok").End());
        using var client = api.CreateClient();

        await client.SendAsync(Request() with { PromptCaching = false }, cancellationToken: Token);

        var body = Assert.Single(api.Requests).Json;
        Assert.Equal("""[{"type":"text","text":"Du bist Werkbank."}]""", body["system"]!.ToJsonString());
        Assert.Null(body["cache_control"]);
        Assert.DoesNotContain("cache_control", body.ToJsonString(), StringComparison.Ordinal);
    }

    private static ModelRequest Request() => new()
    {
        Model = "claude-sonnet-5-5",
        System = "Du bist Werkbank.",
        Messages = [ChatMessage.User("Hallo")],
    };

    private sealed class RecordingObserver : IModelStreamObserver
    {
        public List<string> Text { get; } = [];

        public List<string> Thinking { get; } = [];

        public List<string> ToolUses { get; } = [];

        public List<int> Retries { get; } = [];

        public Action? OnText { get; init; }

        public void OnTextDelta(string text)
        {
            Text.Add(text);
            OnText?.Invoke();
        }

        public void OnThinkingDelta(string thinking) => Thinking.Add(thinking);

        public void OnToolUseStarted(string id, string name) => ToolUses.Add($"{id}:{name}");

        public void OnRetry(int attempt, Exception reason) => Retries.Add(attempt);
    }
}
