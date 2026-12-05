using Werkbank.Core.Llm.Costs;

namespace Werkbank.Core.Configuration;

/// <summary>Model backend (spec AK-5.5).</summary>
public enum LlmBackend
{
    /// <summary>Own Claude subscription via the local Claude Code CLI; only for trying things out locally.</summary>
    ClaudeCode,

    /// <summary>Anthropic API with an API key; required for bench, ablations and all measurements.</summary>
    Api,

    /// <summary>Recorded model responses (tests).</summary>
    Replay,
}

public enum Effort
{
    Low,
    Medium,
    High,
    XHigh,
    Max,
}

public enum CompactionMode
{
    Client,
    Server,
    Off,
}

/// <summary>Permission mode a session starts in (spec AK-4.1).</summary>
public enum SessionMode
{
    Plan,
    Default,
    AutoEdit,
    Auto,
}

/// <summary>All settings of plan.md, section 9, validated. Built by <see cref="WerkbankConfiguration"/>.</summary>
public sealed record WerkbankSettings
{
    public required LlmBackend Backend { get; init; }

    /// <summary>Only used with <see cref="LlmBackend.Api"/>. Never logged or printed.</summary>
    public string? ApiKey { get; init; }

    public required string ClaudeExecutable { get; init; }

    public required string Model { get; init; }

    public required string CompactModel { get; init; }

    public required Effort Effort { get; init; }

    public required CompactionMode Compaction { get; init; }

    public required int CompactThresholdTokens { get; init; }

    public required SessionMode DefaultMode { get; init; }

    public required bool RefusalFallback { get; init; }

    public required int WorkspaceMaxMb { get; init; }

    /// <summary>Raw price overrides, validated when loading; see <see cref="Pricing"/>.</summary>
    public string? ModelPrices { get; init; }

    /// <summary>Tools left out for an ablation (plan.md, section 8); only <see cref="WerkbankConfiguration.AblationTools"/>.</summary>
    public IReadOnlySet<string> DisabledTools { get; init; } = NoTools;

    /// <summary>The one empty tool set, so that settings without an ablation compare equal.</summary>
    public static IReadOnlySet<string> NoTools { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Prompt caching; off only for the control run of the caching evaluation (plan.md, section 8).</summary>
    public bool PromptCaching { get; init; } = true;

    public required int BenchRepeats { get; init; }

    public string? BenchWorkDir { get; init; }

    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>Built-in model prices with the overrides of <c>WERKBANK_MODEL_PRICES</c>.</summary>
    public ModelPricing Pricing() => ModelPricing.WithOverrides(ModelPricing.ParseOverrides(ModelPrices).Prices);
}
