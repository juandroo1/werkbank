using System.Text.Json;
using System.Text.Json.Serialization;

namespace Werkbank.Core.Llm;

/// <summary>
/// A block of a message. Werkbank's own model, independent of the SDK, so transcripts and replays have one format.
/// Blocks are never changed after they are received (append-only history, plan.md, section 5).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextBlock), "text")]
[JsonDerivedType(typeof(ThinkingBlock), "thinking")]
[JsonDerivedType(typeof(RedactedThinkingBlock), "redacted_thinking")]
[JsonDerivedType(typeof(ToolUseBlock), "tool_use")]
[JsonDerivedType(typeof(ToolResultBlock), "tool_result")]
[JsonDerivedType(typeof(OpaqueBlock), "opaque")]
public abstract record ContentBlock;

public sealed record TextBlock(string Text) : ContentBlock;

/// <summary>Thinking with its signature; goes back to the model unchanged.</summary>
public sealed record ThinkingBlock(string Thinking, string Signature) : ContentBlock;

public sealed record RedactedThinkingBlock(string Data) : ContentBlock;

/// <summary>
/// A tool call. <paramref name="Input"/> is the parsed JSON object. If the streamed input was not valid JSON or was cut
/// off, <paramref name="InputError"/> says why, <paramref name="Input"/> is an empty object and the tool must not run.
/// </summary>
public sealed record ToolUseBlock(string Id, string Name, JsonElement Input, string? InputError = null) : ContentBlock
{
    [JsonIgnore]
    public bool HasValidInput => InputError is null;
}

public sealed record ToolResultBlock(string ToolUseId, string Content, bool IsError = false) : ContentBlock;

/// <summary>
/// A block Werkbank does not interpret (for example <c>fallback</c>). Kept as received and sent back unchanged.
/// </summary>
public sealed record OpaqueBlock(JsonElement Raw) : ContentBlock
{
    [JsonIgnore]
    public string BlockType => Raw.TryGetProperty("type", out var type) ? type.GetString() ?? "" : "";
}
