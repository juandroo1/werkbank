using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Werkbank.Core.Llm.ClaudeCode;

/// <summary>
/// Turns a model request into one stateless <c>claude -p</c> call (plan.md, section 3): the system prompt plus the
/// tool protocol as a file, the history as JSON on stdin and a JSON schema for the reply. Claude Code runs without
/// tools of its own; a tool call is part of the structured reply and runs through Werkbank's dispatcher and gate.
/// </summary>
internal static class ClaudeCodePrompt
{
    public const string ToolCallsProperty = "tool_calls";
    public const string AnswerProperty = "answer";

    public const string ToolProtocol = """
        # Tools

        The tools below are executed by Werkbank, not by you; you cannot call them directly. To use them, put the calls into your structured reply:
        - "tool_calls": the tools to run now, each with "name" and "arguments_json" (a JSON object encoded as a string that matches the tool's input schema), and "answer": null. Several independent calls can go into one reply; they run in order. Their results arrive in the next request as tool_result blocks.
        - When you are done: an empty "tool_calls" list and your final answer in "answer".
        Only the tools below exist.
        """;

    public const string ConversationIntro =
        "The conversation so far, as JSON. Each message has a role and content blocks; a tool_result block answers the tool_use block with the same id.";

    public const string ConversationOutro = "Reply to the last message of the conversation.";

    // Readable umlauts; the text goes to a model, not into HTML.
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The frozen system prompt, followed by the tool protocol and every tool with its schema.</summary>
    public static string System(ModelRequest request)
    {
        if (request.Tools.Count == 0)
        {
            return request.System;
        }

        var builder = new StringBuilder(request.System.TrimEnd()).Append("\n\n").Append(ToolProtocol).Append('\n');
        foreach (var tool in request.Tools)
        {
            builder.Append(CultureInfo.InvariantCulture, $"\n## {tool.Name}\n{tool.Description}\nInput schema: {tool.InputSchema.GetRawText()}\n");
        }

        return builder.ToString();
    }

    /// <summary>
    /// The history as JSON, so a tool result (e.g. a file from a foreign repository) stays a string and cannot fake a
    /// turn or a tool result. Thinking and opaque blocks are left out: this backend cannot send them back.
    /// </summary>
    public static string Conversation(IReadOnlyList<ChatMessage> messages)
    {
        var history = new JsonArray();
        foreach (var message in messages)
        {
            var content = new JsonArray([.. message.Content.Select(Block).OfType<JsonNode>()]);
            if (content.Count > 0)
            {
                history.Add(new JsonObject { ["role"] = JsonValue.Create(Role(message.Role)), ["content"] = content });
            }
        }

        return $"{ConversationIntro}\n\n{history.ToJsonString(Indented)}\n\n{ConversationOutro}";
    }

    /// <summary>Schema of the reply; null without tools (the reply is then plain text).</summary>
    public static JsonObject? ReplySchema(IReadOnlyList<ToolDefinition> tools)
    {
        if (tools.Count == 0)
        {
            return null;
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                [ToolCallsProperty] = new JsonObject
                {
                    ["type"] = "array",
                    ["description"] = "Tools to call now; empty when the answer is final.",
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["name"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. tools.Select(tool => (JsonNode)JsonValue.Create(tool.Name))]) },
                            ["arguments_json"] = new JsonObject
                            {
                                ["type"] = "string",
                                ["description"] = "The arguments as a JSON object, encoded as a string; must match the input schema of the tool.",
                            },
                        },
                        ["required"] = new JsonArray("name", "arguments_json"),
                        ["additionalProperties"] = false,
                    },
                },
                [AnswerProperty] = new JsonObject
                {
                    ["description"] = "The final answer; null while tools are called.",
                    ["anyOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, new JsonObject { ["type"] = "null" }),
                },
            },
            ["required"] = new JsonArray(ToolCallsProperty, AnswerProperty),
            ["additionalProperties"] = false,
        };
    }

    private static string Role(ChatRole role) => role switch
    {
        ChatRole.User => "user",
        ChatRole.Assistant => "assistant",
        _ => "system",
    };

    private static JsonObject? Block(ContentBlock block) => block switch
    {
        TextBlock text => new JsonObject { ["type"] = "text", ["text"] = text.Text },
        ToolUseBlock call => new JsonObject
        {
            ["type"] = "tool_use",
            ["id"] = call.Id,
            ["name"] = call.Name,
            ["input"] = JsonNode.Parse(call.Input.GetRawText()),
        },
        ToolResultBlock result => new JsonObject
        {
            ["type"] = "tool_result",
            ["tool_use_id"] = result.ToolUseId,
            ["content"] = result.Content,
            ["is_error"] = result.IsError,
        },
        _ => null,
    };
}
