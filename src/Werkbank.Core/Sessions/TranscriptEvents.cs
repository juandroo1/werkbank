using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;

namespace Werkbank.Core.Sessions;

/// <summary>
/// One line of a transcript (spec AK-7.4). Every line has <c>type</c> and <c>time</c>; readers skip types they do not
/// know, so later tasks can add events (e.g. permission decisions) without a new format version.
/// </summary>
public abstract record TranscriptEvent
{
    [JsonPropertyOrder(-2)]
    public abstract string Type { get; }

    [JsonPropertyOrder(-1)]
    public DateTimeOffset Time { get; init; }
}

/// <summary>First line: everything needed to continue the session exactly as it began.</summary>
public sealed record SessionStartEvent : TranscriptEvent
{
    public const int CurrentFormat = 1;

    public override string Type => "session_start";

    public required int Format { get; init; }

    public required string SessionId { get; init; }

    public required LlmBackend Backend { get; init; }

    public required string Model { get; init; }

    public required Effort Effort { get; init; }

    public required bool RefusalFallback { get; init; }

    /// <summary>Local path of the workspace; the bench replaces it before storing results (plan.md, section 11).</summary>
    public required string Workspace { get; init; }

    /// <summary>Frozen system prompt, verbatim; <c>resume</c> sends exactly this text.</summary>
    public required string SystemPrompt { get; init; }

    /// <summary>Tool definitions as the model saw them.</summary>
    public required IReadOnlyList<ToolDefinition> Tools { get; init; }

    /// <summary>The user allowed network in the sandbox for this session (spec AK-3.3). Missing in older lines: false.</summary>
    public bool NetworkAllowed { get; init; }
}

/// <summary>A user or system message appended to the history (input, tool results, notes).</summary>
public sealed record MessageEvent(ChatMessage Message) : TranscriptEvent
{
    public override string Type => "message";
}

/// <summary>
/// A complete model response. If <paramref name="Appended"/> is true, it is the assistant message of the history at
/// this point; a refusal is recorded but not appended.
/// </summary>
public sealed record ModelResponseEvent(ModelResponse Response, decimal? CostUsd, bool Appended) : TranscriptEvent
{
    public override string Type => "model_response";
}

/// <summary>Metadata of one tool call; its result is in the following <see cref="MessageEvent"/>.</summary>
public sealed record ToolCallEvent(string ToolUseId, string Name, bool Executed, bool IsError, long DurationMs) : TranscriptEvent
{
    public override string Type => "tool_call";
}

/// <summary>End of one run (one user input).</summary>
public sealed record RunEndEvent : TranscriptEvent
{
    public override string Type => "run_end";

    public required AgentRunStatus Status { get; init; }

    public required int Turns { get; init; }

    public required int ToolCalls { get; init; }

    public required TokenUsage Usage { get; init; }

    public decimal? CostUsd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CostIsEstimate { get; init; }

    public required long DurationMs { get; init; }

    public bool Truncated { get; init; }

    public StopDetails? StopDetails { get; init; }

    public string? Error { get; init; }
}

/// <summary>The session was continued with <c>werkbank resume</c>.</summary>
public sealed record SessionResumedEvent : TranscriptEvent
{
    public override string Type => "session_resumed";
}

/// <summary>JSON settings of transcripts: those of <see cref="ModelJson"/>, one line per event.</summary>
public static class TranscriptJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(ModelJson.Options) { WriteIndented = false, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        options.Converters.Add(new JsonStringEnumConverter<LlmBackend>(JsonNamingPolicy.KebabCaseLower));
        options.Converters.Add(new JsonStringEnumConverter<Effort>(new LowerCase()));
        options.Converters.Add(new JsonStringEnumConverter<AgentRunStatus>(JsonNamingPolicy.SnakeCaseLower));
        options.MakeReadOnly();
        return options;
    }

    /// <summary>Same names as in <c>.env</c>, e.g. <c>xhigh</c>.</summary>
    private sealed class LowerCase : JsonNamingPolicy
    {
        public override string ConvertName(string name) => name.ToLowerInvariant();
    }
}
