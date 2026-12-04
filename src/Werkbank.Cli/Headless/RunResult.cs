using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

using Werkbank.Core.Agent;

namespace Werkbank.Cli.Headless;

/// <summary>The result of <c>werkbank run --json</c> (spec AK-7.2), one JSON object on stdout.</summary>
public sealed record RunResult
{
    /// <summary>completed, max_turns, budget, context_limit, cancelled, refused or error.</summary>
    public required string Status { get; init; }

    public required int ExitCode { get; init; }

    /// <summary>Null if the session did not start.</summary>
    public string? SessionId { get; init; }

    public required string Mode { get; init; }

    public string? Model { get; init; }

    /// <summary>The last answer of the model.</summary>
    public string Summary { get; init; } = "";

    /// <summary>The last answer was cut off at max_tokens.</summary>
    public bool Truncated { get; init; }

    public string? Error { get; init; }

    public RunRefusal? Refusal { get; init; }

    /// <summary>Unified diff against the commit at the start, new files included.</summary>
    public string Diff { get; init; } = "";

    public bool DiffTruncated { get; init; }

    /// <summary>Null if the session did not start.</summary>
    public RunMetrics? Metrics { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        // Keeps umlauts readable; control characters are still escaped.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static RunResult FromJson(string json) => JsonSerializer.Deserialize<RunResult>(json, Options)!;

    /// <summary>The name of a status in the JSON output.</summary>
    public static string StatusName(AgentRunStatus status) => status switch
    {
        AgentRunStatus.Completed => "completed",
        AgentRunStatus.MaxTurns => "max_turns",
        AgentRunStatus.Budget => "budget",
        AgentRunStatus.ContextLimit => "context_limit",
        AgentRunStatus.Cancelled => "cancelled",
        AgentRunStatus.Refused => "refused",
        _ => "error",
    };

    /// <summary>Exit codes (spec AK-7.3): success, abort, refusal by the model, error.</summary>
    public static int ExitCodeOf(AgentRunStatus status) => status switch
    {
        AgentRunStatus.Completed => ExitCodes.Ok,
        AgentRunStatus.Refused => ExitCodes.Refused,
        AgentRunStatus.Error => ExitCodes.Error,
        _ => ExitCodes.Aborted,
    };
}

public sealed record RunRefusal(string? Category, string? Explanation);

public sealed record RunMetrics
{
    public required int Turns { get; init; }

    public required int ToolCalls { get; init; }

    public required long InputTokens { get; init; }

    public required long OutputTokens { get; init; }

    public required long CacheReadInputTokens { get; init; }

    public required long CacheCreationInputTokens { get; init; }

    /// <summary>Null if a model has no price.</summary>
    public required decimal? CostUsd { get; init; }

    public required bool CostIsEstimate { get; init; }

    public required long DurationMs { get; init; }

    public required int Compactions { get; init; }

    [JsonIgnore]
    public long TotalTokens => InputTokens + OutputTokens + CacheReadInputTokens + CacheCreationInputTokens;
}
