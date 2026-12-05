using System.Text.Json;
using System.Text.Json.Nodes;

using Werkbank.Core.Configuration;

namespace Werkbank.Core.Llm.Anthropic;

/// <summary>
/// Turns a <see cref="ModelRequest"/> into the body of <c>POST /v1/messages</c> in wire format. Blocks of earlier
/// responses go back exactly as received (thinking with signature, unknown blocks raw), so the history stays
/// append-only (plan.md, section 5).
/// </summary>
internal static class RequestBuilder
{
    public const string FallbackBeta = "server-side-fallback-2026-07-01";
    public const string CompactionBeta = "compact-2026-01-12";

    public static JsonObject Body(ModelRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Prompt caching (plan.md, section 5): a breakpoint on the system block caches tools and system prompt, the
        // automatic one at request level follows the growing history. Both 5 minutes. Without caching (control run of
        // the caching evaluation, plan.md, section 8) neither is set.
        var system = new JsonObject { ["type"] = "text", ["text"] = request.System };
        var body = new JsonObject
        {
            ["model"] = request.Model,
            ["max_tokens"] = request.MaxTokens,
            ["system"] = new JsonArray(system),
        };
        if (request.PromptCaching)
        {
            system["cache_control"] = Ephemeral();
            body["cache_control"] = Ephemeral();
        }

        body["messages"] = new JsonArray([.. request.Messages.Select(Message)]);
        body["thinking"] = new JsonObject { ["type"] = "adaptive", ["display"] = "summarized" };
        body["output_config"] = new JsonObject { ["effort"] = EffortName(request.Effort) };

        if (request.Tools.Count > 0)
        {
            body["tools"] = new JsonArray([.. request.Tools.Select(Tool)]);
        }

        if (request.RefusalFallback)
        {
            body["fallbacks"] = "default";
        }

        if (request.ServerCompaction is { } compaction)
        {
            body["context_management"] = new JsonObject
            {
                ["edits"] = new JsonArray(new JsonObject
                {
                    ["type"] = "compact_20260112",
                    ["trigger"] = new JsonObject { ["type"] = "input_tokens", ["value"] = compaction.TriggerTokens },
                    ["instructions"] = compaction.Instructions,
                }),
            };
        }

        return body;
    }

    public static IReadOnlyList<string> Betas(ModelRequest request)
    {
        var betas = new List<string>();
        if (request.RefusalFallback)
        {
            betas.Add(FallbackBeta);
        }

        if (request.ServerCompaction is not null)
        {
            betas.Add(CompactionBeta);
        }

        return betas;
    }

    private static JsonObject Ephemeral() => new() { ["type"] = "ephemeral" };

    public static string EffortName(Effort effort) => effort switch
    {
        Effort.Low => "low",
        Effort.Medium => "medium",
        Effort.High => "high",
        Effort.XHigh => "xhigh",
        Effort.Max => "max",
        _ => throw new ArgumentOutOfRangeException(nameof(effort), effort, null),
    };

    private static JsonObject Tool(ToolDefinition tool)
    {
        var json = new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description,
            ["input_schema"] = JsonNode.Parse(tool.InputSchema.GetRawText()),
        };

        if (tool.EagerInputStreaming)
        {
            json["eager_input_streaming"] = true;
        }

        return json;
    }

    private static JsonObject Message(ChatMessage message)
    {
        if (message.Role == ChatRole.System)
        {
            // Mid-conversation system message: plain text content.
            var text = string.Concat(message.Content.OfType<TextBlock>().Select(block => block.Text));
            return new JsonObject { ["role"] = "system", ["content"] = text };
        }

        return new JsonObject
        {
            ["role"] = message.Role == ChatRole.User ? "user" : "assistant",
            ["content"] = new JsonArray([.. message.Content.Select(Block)]),
        };
    }

    private static JsonNode Block(ContentBlock block) => block switch
    {
        TextBlock text => new JsonObject { ["type"] = "text", ["text"] = text.Text },
        ThinkingBlock thinking => new JsonObject { ["type"] = "thinking", ["thinking"] = thinking.Thinking, ["signature"] = thinking.Signature },
        RedactedThinkingBlock redacted => new JsonObject { ["type"] = "redacted_thinking", ["data"] = redacted.Data },
        ToolUseBlock toolUse => new JsonObject
        {
            ["type"] = "tool_use",
            ["id"] = toolUse.Id,
            ["name"] = toolUse.Name,
            ["input"] = JsonNode.Parse(toolUse.Input.GetRawText()),
        },
        ToolResultBlock result => ToolResult(result),
        OpaqueBlock opaque => JsonNode.Parse(opaque.Raw.GetRawText())!,
        _ => throw new ArgumentOutOfRangeException(nameof(block), block.GetType().Name, null),
    };

    private static JsonObject ToolResult(ToolResultBlock result)
    {
        var json = new JsonObject
        {
            ["type"] = "tool_result",
            ["tool_use_id"] = result.ToolUseId,
            ["content"] = result.Content,
        };

        if (result.IsError)
        {
            json["is_error"] = true;
        }

        return json;
    }

    internal static Dictionary<string, JsonElement> ToElements(JsonObject body) =>
        body.ToDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value));
}
