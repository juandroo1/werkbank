using System.Text;
using System.Text.Json;

namespace Werkbank.Core.Llm.Anthropic;

/// <summary>The stream ended or failed before <c>message_stop</c>; the partial answer is unusable.</summary>
public sealed class StreamInterruptedException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Builds a <see cref="ModelResponse"/> from the server-sent events of the Messages API, in their wire format
/// (plan.md, section 3): text, thinking with signature, tool input from <c>input_json_delta</c>, usage from
/// <c>message_start</c> and <c>message_delta</c>. Unknown blocks are kept as <see cref="OpaqueBlock"/>.
/// </summary>
internal sealed class StreamAccumulator(IModelStreamObserver? observer)
{
    private readonly SortedDictionary<long, BlockBuilder> blocks = [];
    private string model = "";
    private TokenUsage startUsage = TokenUsage.Zero;
    private JsonElement? deltaUsage;
    private string? stopReason;
    private StopDetails? stopDetails;

    public bool Started { get; private set; }

    public bool Completed { get; private set; }

    public void Add(JsonElement streamEvent)
    {
        var type = streamEvent.GetProperty("type").GetString();
        switch (type)
        {
            case "message_start":
                var message = streamEvent.GetProperty("message");
                model = message.TryGetProperty("model", out var modelName) ? modelName.GetString() ?? "" : "";
                startUsage = message.TryGetProperty("usage", out var usage) ? ReadUsage(usage, TokenUsage.Zero) : TokenUsage.Zero;
                Started = true;
                break;

            case "content_block_start":
                var index = streamEvent.GetProperty("index").GetInt64();
                var builder = new BlockBuilder(streamEvent.GetProperty("content_block").Clone());
                blocks[index] = builder;
                if (builder.Type == "tool_use")
                {
                    observer?.OnToolUseStarted(builder.Start.GetProperty("id").GetString() ?? "", builder.Start.GetProperty("name").GetString() ?? "");
                }

                break;

            case "content_block_delta":
                AddDelta(blocks[streamEvent.GetProperty("index").GetInt64()], streamEvent.GetProperty("delta"));
                break;

            case "content_block_stop":
                blocks[streamEvent.GetProperty("index").GetInt64()].Stopped = true;
                break;

            case "message_delta":
                var delta = streamEvent.GetProperty("delta");
                if (delta.TryGetProperty("stop_reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                {
                    stopReason = reason.GetString();
                }

                if (delta.TryGetProperty("stop_details", out var details) && details.ValueKind == JsonValueKind.Object)
                {
                    stopDetails = new StopDetails(OptionalString(details, "category"), OptionalString(details, "explanation"));
                }

                if (streamEvent.TryGetProperty("usage", out var cumulative))
                {
                    deltaUsage = cumulative.Clone();
                }

                break;

            case "message_stop":
                Completed = true;
                break;

            case "error":
                var error = streamEvent.TryGetProperty("error", out var body) ? body.GetRawText() : streamEvent.GetRawText();
                throw new StreamInterruptedException($"Fehler im Stream: {error}");

            default:
                // ping and event types Werkbank does not know yet.
                break;
        }
    }

    public ModelResponse Build()
    {
        if (!Completed)
        {
            throw new StreamInterruptedException("Der Stream endete vor message_stop.");
        }

        var reason = ParseStopReason(stopReason);
        var content = blocks.Values.Select(block => block.Build()).ToList();
        if (reason == StopReason.MaxTokens && content.Count > 0 && content[^1] is ToolUseBlock last)
        {
            // A tool input cut off at max_tokens may still parse; it is never complete.
            content[^1] = last with
            {
                Input = EmptyObject,
                InputError = "The tool input was cut off at max_tokens. Work in smaller steps, e.g. write a large file in several edits.",
            };
        }

        return new ModelResponse
        {
            Model = model,
            Content = WithoutBlocksBeforeFallback(content),
            StopReason = reason,
            StopDetails = stopDetails,
            Usage = BuildUsage(),
        };
    }

    /// <summary>
    /// After a refusal fallback, thinking and tool calls before the last <c>fallback</c> block must not be sent back
    /// (they belong to the declined attempt). Dropping them here keeps the stored history equal to what is sent.
    /// </summary>
    private static List<ContentBlock> WithoutBlocksBeforeFallback(List<ContentBlock> content)
    {
        var lastFallback = content.FindLastIndex(block => block is OpaqueBlock { BlockType: "fallback" });
        if (lastFallback < 0)
        {
            return content;
        }

        return content
            .Where((block, index) => index > lastFallback || block is not (ThinkingBlock or RedactedThinkingBlock or ToolUseBlock))
            .ToList();
    }

    private List<ModelUsage> BuildUsage()
    {
        var final = deltaUsage is { } delta ? ReadUsage(delta, startUsage) : startUsage;
        if (deltaUsage is { } withIterations
            && withIterations.TryGetProperty("iterations", out var iterations)
            && iterations.ValueKind == JsonValueKind.Array
            && iterations.GetArrayLength() > 0)
        {
            // With a fallback, top-level usage covers only the last attempt; iterations list every attempt.
            return iterations.EnumerateArray()
                .Select(entry => new ModelUsage(OptionalString(entry, "model") ?? model, ReadUsage(entry, TokenUsage.Zero)))
                .ToList();
        }

        return [new ModelUsage(model, final)];
    }

    private void AddDelta(BlockBuilder block, JsonElement delta)
    {
        switch (delta.GetProperty("type").GetString())
        {
            case "text_delta":
                var text = delta.GetProperty("text").GetString() ?? "";
                block.Text.Append(text);
                observer?.OnTextDelta(text);
                break;
            case "thinking_delta":
                var thinking = delta.GetProperty("thinking").GetString() ?? "";
                block.Text.Append(thinking);
                observer?.OnThinkingDelta(thinking);
                break;
            case "signature_delta":
                block.Signature.Append(delta.GetProperty("signature").GetString());
                break;
            case "input_json_delta":
                block.Text.Append(delta.GetProperty("partial_json").GetString());
                break;
            case "compaction_delta":
                // Server-side compaction: the summary arrives as content of the compaction block.
                if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                {
                    block.Text.Append(content.GetString());
                }

                break;
            default:
                // citations_delta and others: not used by Werkbank.
                break;
        }
    }

    private static TokenUsage ReadUsage(JsonElement usage, TokenUsage fallback) => new(
        OptionalLong(usage, "input_tokens") ?? fallback.InputTokens,
        OptionalLong(usage, "output_tokens") ?? fallback.OutputTokens,
        OptionalLong(usage, "cache_read_input_tokens") ?? fallback.CacheReadInputTokens,
        OptionalLong(usage, "cache_creation_input_tokens") ?? fallback.CacheCreationInputTokens);

    private static long? OptionalLong(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt64() : null;

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static StopReason ParseStopReason(string? reason) => reason switch
    {
        "end_turn" => StopReason.EndTurn,
        "tool_use" => StopReason.ToolUse,
        "max_tokens" => StopReason.MaxTokens,
        "stop_sequence" => StopReason.StopSequence,
        "pause_turn" => StopReason.PauseTurn,
        "refusal" => StopReason.Refusal,
        _ => StopReason.Unknown,
    };

    internal static JsonElement EmptyObject { get; } = JsonDocument.Parse("{}").RootElement.Clone();

    private sealed class BlockBuilder(JsonElement start)
    {
        public JsonElement Start { get; } = start;

        public string Type { get; } = start.GetProperty("type").GetString() ?? "";

        public StringBuilder Text { get; } = new();

        public StringBuilder Signature { get; } = new();

        public bool Stopped { get; set; }

        public ContentBlock Build() => Type switch
        {
            "text" => new TextBlock(StartString("text") + Text),
            "thinking" => new ThinkingBlock(StartString("thinking") + Text, StartString("signature") + Signature),
            "redacted_thinking" => new RedactedThinkingBlock(StartString("data")),
            "tool_use" => BuildToolUse(),
            "compaction" => BuildCompaction(),
            _ => new OpaqueBlock(Start),
        };

        private ToolUseBlock BuildToolUse()
        {
            var id = StartString("id");
            var name = StartString("name");
            if (!Stopped)
            {
                return new ToolUseBlock(id, name, EmptyObject, "The tool input is incomplete (the block was not finished). Work in smaller steps, e.g. write a large file in several edits.");
            }

            var json = Text.Length == 0 ? "{}" : Text.ToString();
            try
            {
                using var document = JsonDocument.Parse(json);
                return document.RootElement.ValueKind == JsonValueKind.Object
                    ? new ToolUseBlock(id, name, document.RootElement.Clone())
                    : new ToolUseBlock(id, name, EmptyObject, $"The tool input is not a JSON object: {Shorten(json)}");
            }
            catch (JsonException)
            {
                return new ToolUseBlock(id, name, EmptyObject, $"The tool input is not valid JSON: {Shorten(json)}");
            }
        }

        /// <summary>The compaction block as received, with the content of its deltas; sent back unchanged.</summary>
        private OpaqueBlock BuildCompaction()
        {
            if (Text.Length == 0)
            {
                return new OpaqueBlock(Start);
            }

            var json = System.Text.Json.Nodes.JsonNode.Parse(Start.GetRawText())!.AsObject();
            json["content"] = StartString("content") + Text;
            return new OpaqueBlock(JsonSerializer.SerializeToElement(json));
        }

        private string StartString(string name) =>
            Start.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

        private static string Shorten(string json) => json.Length <= 2_000 ? json : json[..2_000] + " …";
    }
}
