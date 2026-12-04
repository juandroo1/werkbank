using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Werkbank.Core.Llm.Anthropic;

namespace Werkbank.Core.Tests.Llm.Anthropic;

/// <summary>
/// Stands in for the Messages API at the HTTP level: answers with prepared server-sent events and records each request.
/// Tests never reach the real API.
/// </summary>
internal sealed class FakeAnthropicApi : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public FakeAnthropicApi Stream(SseScript script) => Enqueue(() => Sse(script.ToString()));

    /// <summary>Sends the start of the script, then fails while reading, like a dropped connection.</summary>
    public FakeAnthropicApi BrokenStream(SseScript script, int keepEvents) => Enqueue(() =>
    {
        var prefix = Encoding.UTF8.GetBytes(script.ToString(keepEvents));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new FailingStream(prefix)) { Headers = { { "Content-Type", "text/event-stream" } } },
        };
    });

    public FakeAnthropicApi Error(HttpStatusCode status, string type, string message) => Enqueue(() =>
        new HttpResponseMessage(status)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { type = "error", error = new { type, message } }),
                Encoding.UTF8,
                "application/json"),
        });

    /// <summary>Creates the client under test; the only way tests create one (architecture test).</summary>
    public AnthropicModelClient CreateClient(int sdkMaxRetries = 0) =>
        new("sk-ant-test-key", new HttpClient(this, disposeHandler: false), sdkMaxRetries);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .ToDictionary(header => header.Key.ToLowerInvariant(), header => string.Join(",", header.Value)),
            body));

        if (responses.Count == 0)
        {
            throw new InvalidOperationException("FakeAnthropicApi: keine Antwort mehr vorbereitet.");
        }

        return responses.Dequeue()();
    }

    private FakeAnthropicApi Enqueue(Func<HttpResponseMessage> response)
    {
        responses.Enqueue(response);
        return this;
    }

    private static HttpResponseMessage Sse(string text) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(text, Encoding.UTF8, "text/event-stream"),
    };

    private sealed class FailingStream(byte[] prefix) : MemoryStream(prefix)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            return read > 0 ? read : throw new IOException("Verbindung abgebrochen (Test).");
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            return read > 0 ? read : throw new IOException("Verbindung abgebrochen (Test).");
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}

internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string Body)
{
    public JsonNode Json => JsonNode.Parse(Body)!;
}

/// <summary>Builds the server-sent events of one streamed response, in the wire format of the Messages API.</summary>
internal sealed class SseScript
{
    private readonly List<(string Name, JsonObject Data)> events = [];
    private int nextIndex;

    public static SseScript Start(string model = "claude-sonnet-5-5", long inputTokens = 100, long cacheRead = 0, long cacheWrite = 0)
    {
        var script = new SseScript();
        script.Add("message_start", new JsonObject
        {
            ["type"] = "message_start",
            ["message"] = new JsonObject
            {
                ["id"] = "msg_test",
                ["type"] = "message",
                ["role"] = "assistant",
                ["model"] = model,
                ["content"] = new JsonArray(),
                ["stop_reason"] = null,
                ["usage"] = new JsonObject
                {
                    ["input_tokens"] = inputTokens,
                    ["output_tokens"] = 1,
                    ["cache_read_input_tokens"] = cacheRead,
                    ["cache_creation_input_tokens"] = cacheWrite,
                },
            },
        });
        return script;
    }

    public SseScript Text(params string[] chunks) =>
        Block(new JsonObject { ["type"] = "text", ["text"] = "" }, chunks.Select(chunk => new JsonObject { ["type"] = "text_delta", ["text"] = chunk }));

    public SseScript Thinking(string thinking, string signature) =>
        Block(
            new JsonObject { ["type"] = "thinking", ["thinking"] = "", ["signature"] = "" },
            [
                new JsonObject { ["type"] = "thinking_delta", ["thinking"] = thinking },
                new JsonObject { ["type"] = "signature_delta", ["signature"] = signature },
            ]);

    public SseScript ToolUse(string id, string name, params string[] jsonChunks) =>
        Block(
            new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = new JsonObject() },
            jsonChunks.Select(chunk => new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = chunk }));

    /// <summary>A tool call whose block never stops (stream cut by max_tokens).</summary>
    public SseScript UnfinishedToolUse(string id, string name, string partialJson)
    {
        var index = nextIndex++;
        Add("content_block_start", new JsonObject
        {
            ["type"] = "content_block_start",
            ["index"] = index,
            ["content_block"] = new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = new JsonObject() },
        });
        Add("content_block_delta", new JsonObject
        {
            ["type"] = "content_block_delta",
            ["index"] = index,
            ["delta"] = new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = partialJson },
        });
        return this;
    }

    public SseScript Raw(JsonObject contentBlock) => Block(contentBlock, []);

    public SseScript Raw(JsonObject contentBlock, params JsonObject[] deltas) => Block(contentBlock, deltas);

    public SseScript Ping() => Add("ping", new JsonObject { ["type"] = "ping" });

    public SseScript ErrorEvent(string type, string message) =>
        Add("error", new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["type"] = type, ["message"] = message } });

    public SseScript End(string stopReason = "end_turn", long outputTokens = 50, JsonObject? stopDetails = null, JsonArray? iterations = null)
    {
        var usage = new JsonObject { ["output_tokens"] = outputTokens };
        if (iterations is not null)
        {
            usage["iterations"] = iterations;
        }

        var delta = new JsonObject { ["stop_reason"] = stopReason, ["stop_sequence"] = null };
        if (stopDetails is not null)
        {
            delta["stop_details"] = stopDetails;
        }

        Add("message_delta", new JsonObject { ["type"] = "message_delta", ["delta"] = delta, ["usage"] = usage });
        return Add("message_stop", new JsonObject { ["type"] = "message_stop" });
    }

    public override string ToString() => ToString(events.Count);

    public string ToString(int keepEvents) =>
        string.Concat(events.Take(keepEvents).Select(item => $"event: {item.Name}\ndata: {item.Data.ToJsonString()}\n\n"));

    private SseScript Block(JsonObject start, IEnumerable<JsonObject> deltas)
    {
        var index = nextIndex++;
        Add("content_block_start", new JsonObject { ["type"] = "content_block_start", ["index"] = index, ["content_block"] = start });
        foreach (var delta in deltas)
        {
            Add("content_block_delta", new JsonObject { ["type"] = "content_block_delta", ["index"] = index, ["delta"] = delta });
        }

        return Add("content_block_stop", new JsonObject { ["type"] = "content_block_stop", ["index"] = index });
    }

    private SseScript Add(string name, JsonObject data)
    {
        events.Add((name, data));
        return this;
    }
}
