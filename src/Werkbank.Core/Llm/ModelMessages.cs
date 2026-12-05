using System.Text.Json;
using System.Text.Json.Serialization;

using Werkbank.Core.Configuration;

namespace Werkbank.Core.Llm;

public enum ChatRole
{
    User,
    Assistant,

    /// <summary>Mid-conversation system message, e.g. a mode change (plan.md, section 3).</summary>
    System,
}

public sealed record ChatMessage(ChatRole Role, IReadOnlyList<ContentBlock> Content)
{
    public static ChatMessage User(string text) => new(ChatRole.User, [new TextBlock(text)]);

    public static ChatMessage System(string text) => new(ChatRole.System, [new TextBlock(text)]);
}

/// <summary>A tool as offered to the model. The list is fixed for a whole session (plan.md, section 3).</summary>
/// <param name="Name">Tool name.</param>
/// <param name="Description">Description from <c>prompts/</c>.</param>
/// <param name="InputSchema">JSON schema of the input (an object schema).</param>
/// <param name="EagerInputStreaming">
/// Stream the input without server-side buffering; for tools with large inputs (<c>write_file</c>, <c>edit_file</c>).
/// The input is then not validated by the API, Werkbank validates it itself.
/// </param>
public sealed record ToolDefinition(string Name, string Description, JsonElement InputSchema, bool EagerInputStreaming = false);

public sealed record ModelRequest
{
    public const int DefaultMaxTokens = 64_000;

    public required string Model { get; init; }

    /// <summary>System prompt, frozen at session start.</summary>
    public required string System { get; init; }

    public IReadOnlyList<ToolDefinition> Tools { get; init; } = [];

    public required IReadOnlyList<ChatMessage> Messages { get; init; }

    public int MaxTokens { get; init; } = DefaultMaxTokens;

    public Effort Effort { get; init; } = Effort.Medium;

    /// <summary>Server-side fallback on a refusal; always off in the bench.</summary>
    public bool RefusalFallback { get; init; }

    /// <summary>Cache breakpoints on the system prompt and the last message (plan.md, section 5).</summary>
    public bool PromptCaching { get; init; } = true;

    /// <summary>Server-side compaction (backend <c>api</c>); null for none (plan.md, section 5).</summary>
    public ServerCompaction? ServerCompaction { get; init; }
}

/// <summary>Server-side compaction at a threshold: the API summarizes the history itself and returns a compaction block.</summary>
/// <param name="TriggerTokens">Input tokens at which the API compacts; at least <see cref="MinTriggerTokens"/>.</param>
/// <param name="Instructions">Replaces the default summarization prompt completely.</param>
public sealed record ServerCompaction(int TriggerTokens, string Instructions)
{
    public const int MinTriggerTokens = 50_000;
}

public enum StopReason
{
    Unknown,
    EndTurn,
    ToolUse,
    MaxTokens,
    StopSequence,
    PauseTurn,
    Refusal,
}

/// <summary>Why the model declined (only with <see cref="StopReason.Refusal"/>).</summary>
public sealed record StopDetails(string? Category, string? Explanation);

/// <summary>Tokens of one model call, as reported by the API.</summary>
public sealed record TokenUsage(long InputTokens, long OutputTokens, long CacheReadInputTokens, long CacheCreationInputTokens)
{
    public static TokenUsage Zero { get; } = new(0, 0, 0, 0);

    /// <summary>Context size of the request: input plus cache read and cache write (plan.md, section 5).</summary>
    [JsonIgnore]
    public long ContextTokens => InputTokens + CacheReadInputTokens + CacheCreationInputTokens;

    public TokenUsage Add(TokenUsage other) => new(
        InputTokens + other.InputTokens,
        OutputTokens + other.OutputTokens,
        CacheReadInputTokens + other.CacheReadInputTokens,
        CacheCreationInputTokens + other.CacheCreationInputTokens);
}

/// <summary>Tokens of one attempt and the model that ran it (more than one with a refusal fallback).</summary>
public sealed record ModelUsage(string Model, TokenUsage Usage);

public sealed record ModelResponse
{
    /// <summary>The model that produced the message (the fallback model if one took over).</summary>
    public required string Model { get; init; }

    public required IReadOnlyList<ContentBlock> Content { get; init; }

    public required StopReason StopReason { get; init; }

    public StopDetails? StopDetails { get; init; }

    /// <summary>Usage per attempt; billing and cost are computed per entry.</summary>
    public required IReadOnlyList<ModelUsage> Usage { get; init; }

    /// <summary>Tokens are an estimate (backend <c>claude-code</c>); costs derived from them are marked as such (spec AK-5.2).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UsageIsEstimate { get; init; }

    [JsonIgnore]
    public TokenUsage TotalUsage => Usage.Aggregate(TokenUsage.Zero, (sum, entry) => sum.Add(entry.Usage));

    /// <summary>
    /// Size of the context of this request (plan.md, section 5): input + cache read + cache write of the last attempt
    /// (with a refusal fallback or server compaction, <see cref="Usage"/> lists several).
    /// </summary>
    [JsonIgnore]
    public long ContextTokens => Usage.Count == 0
        ? 0
        : Usage[^1].Usage.InputTokens + Usage[^1].Usage.CacheReadInputTokens + Usage[^1].Usage.CacheCreationInputTokens;

    /// <summary>Compaction blocks of server-side compaction in this response.</summary>
    [JsonIgnore]
    public int ServerCompactions => Content.Count(block => block is OpaqueBlock { BlockType: "compaction" });

    [JsonIgnore]
    public IEnumerable<ToolUseBlock> ToolUses => Content.OfType<ToolUseBlock>();

    /// <summary>The response as an assistant message for the history.</summary>
    public ChatMessage ToMessage() => new(ChatRole.Assistant, Content);
}

/// <summary>Receives the stream as it arrives, e.g. for the terminal. All methods are optional.</summary>
public interface IModelStreamObserver
{
    void OnTextDelta(string text)
    {
    }

    void OnThinkingDelta(string thinking)
    {
    }

    void OnToolUseStarted(string id, string name)
    {
    }

    /// <summary>The stream broke off; the partial answer is discarded and the request sent again.</summary>
    void OnRetry(int attempt, Exception reason)
    {
    }
}

/// <summary>Model backend (plan.md, section 1). Implementations: Anthropic API, Claude Code (task 1.4), replay.</summary>
public interface IModelClient
{
    Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default);
}

/// <summary>JSON settings shared by transcripts and replays.</summary>
public static class ModelJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new JsonStringEnumConverter<ChatRole>(JsonNamingPolicy.SnakeCaseLower),
            new JsonStringEnumConverter<StopReason>(JsonNamingPolicy.SnakeCaseLower),
        },
    };
}
