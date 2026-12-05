using System.Collections;
using System.Globalization;

using Werkbank.Core.Llm.Costs;

namespace Werkbank.Core.Configuration;

/// <summary>Result of loading the configuration: settings or the list of errors, and the .env files that were read.</summary>
public sealed record ConfigurationResult(WerkbankSettings? Settings, IReadOnlyList<string> Errors, IReadOnlyList<string> LoadedFiles)
{
    public bool IsValid => Settings is not null;
}

/// <summary>
/// Loads the settings of plan.md, section 9. Order: environment variables, then .env files, then defaults; an empty
/// value counts as not set. .env files are only read from the Werkbank repository (development with <c>dotnet run</c>)
/// and from <c>~/.werkbank/.env</c>, never from the current directory or the workspace: a foreign repository could
/// otherwise choose the mode or the key (plan.md, section 11).
/// </summary>
public static class WerkbankConfiguration
{
    public const string SolutionFileName = "Werkbank.slnx";

    /// <summary>The tools an ablation may leave out (plan.md, section 8): the edit tool and the planning tool.</summary>
    public static IReadOnlyList<string> AblationTools { get; } = ["edit_file", "todo_write"];

    /// <summary>Settings of the running process.</summary>
    public static ConfigurationResult FromProcess()
    {
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            environment[(string)entry.Key] = entry.Value as string;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Load(environment, DefaultEnvFiles(home, AppContext.BaseDirectory));
    }

    /// <summary>
    /// The .env files in order of precedence: <c>.env</c> in the Werkbank repository (found upwards from
    /// <paramref name="appBaseDirectory"/> by <c>Werkbank.slnx</c>), then <c>.werkbank/.env</c> in <paramref name="userHome"/>.
    /// </summary>
    public static IReadOnlyList<string> DefaultEnvFiles(string userHome, string appBaseDirectory)
    {
        var files = new List<string>();
        for (var directory = new DirectoryInfo(appBaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                files.Add(Path.Combine(directory.FullName, ".env"));
                break;
            }
        }

        if (!string.IsNullOrWhiteSpace(userHome))
        {
            files.Add(Path.Combine(userHome, ".werkbank", ".env"));
        }

        return files;
    }

    public static ConfigurationResult Load(IReadOnlyDictionary<string, string?> environment, IReadOnlyList<string> envFiles)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(envFiles);

        var loadedFiles = new List<string>();
        var fileValues = new List<IReadOnlyDictionary<string, string>>();
        foreach (var file in envFiles.Where(File.Exists))
        {
            fileValues.Add(EnvFile.Parse(File.ReadAllText(file)));
            loadedFiles.Add(file);
        }

        var reader = new Reader(environment, fileValues);
        var settings = new WerkbankSettings
        {
            Backend = reader.Choice("WERKBANK_LLM_BACKEND", LlmBackend.ClaudeCode, Backends),
            ApiKey = reader.Value("ANTHROPIC_API_KEY"),
            ClaudeExecutable = reader.Value("WERKBANK_CLAUDE_EXECUTABLE") ?? "claude",
            Model = reader.Value("WERKBANK_MODEL") ?? "claude-sonnet-5-5",
            CompactModel = reader.Value("WERKBANK_COMPACT_MODEL") ?? "claude-sonnet-5-5",
            Effort = reader.Choice("WERKBANK_EFFORT", Effort.Medium, Efforts),
            Compaction = reader.Choice("WERKBANK_COMPACTION", CompactionMode.Client, Compactions),
            CompactThresholdTokens = reader.PositiveInt("WERKBANK_COMPACT_THRESHOLD_TOKENS", 150_000),
            DefaultMode = reader.Choice("WERKBANK_DEFAULT_MODE", SessionMode.Default, Modes),
            RefusalFallback = reader.Choice("WERKBANK_REFUSAL_FALLBACK", true, Booleans),
            WorkspaceMaxMb = reader.PositiveInt("WERKBANK_WORKSPACE_MAX_MB", 2048),
            ModelPrices = reader.Value("WERKBANK_MODEL_PRICES"),
            DisabledTools = reader.ToolList("WERKBANK_DISABLED_TOOLS", AblationTools),
            PromptCaching = reader.Choice("WERKBANK_PROMPT_CACHING", true, Booleans),
            BenchRepeats = reader.PositiveInt("BENCH_REPEATS", 3),
            BenchWorkDir = reader.Value("BENCH_WORK_DIR"),
        };

        reader.Errors.AddRange(ModelPricing.ParseOverrides(settings.ModelPrices).Errors);
        if (settings.Compaction == CompactionMode.Server)
        {
            // Server-side compaction is a feature of the API (beta) with a minimum trigger (plan.md, section 5).
            if (settings.Backend != LlmBackend.Api)
            {
                reader.Errors.Add("WERKBANK_COMPACTION=server braucht WERKBANK_LLM_BACKEND=api.");
            }

            if (settings.CompactThresholdTokens < Llm.ServerCompaction.MinTriggerTokens)
            {
                reader.Errors.Add($"WERKBANK_COMPACTION=server braucht WERKBANK_COMPACT_THRESHOLD_TOKENS von mindestens {Llm.ServerCompaction.MinTriggerTokens}.");
            }
        }

        return reader.Errors.Count == 0
            ? new ConfigurationResult(settings, [], loadedFiles)
            : new ConfigurationResult(null, reader.Errors, loadedFiles);
    }

    /// <summary>Text of a backend as written in .env.</summary>
    public static string Name(LlmBackend backend) => Backends.Single(pair => pair.Value == backend).Key;

    public static string Name(Effort effort) => Efforts.Single(pair => pair.Value == effort).Key;

    public static string Name(SessionMode mode) => Modes.Single(pair => pair.Value == mode).Key;

    private static readonly Dictionary<string, LlmBackend> Backends = new(StringComparer.Ordinal)
    {
        ["claude-code"] = LlmBackend.ClaudeCode,
        ["api"] = LlmBackend.Api,
        ["replay"] = LlmBackend.Replay,
    };

    private static readonly Dictionary<string, Effort> Efforts = new(StringComparer.Ordinal)
    {
        ["low"] = Effort.Low,
        ["medium"] = Effort.Medium,
        ["high"] = Effort.High,
        ["xhigh"] = Effort.XHigh,
        ["max"] = Effort.Max,
    };

    private static readonly Dictionary<string, CompactionMode> Compactions = new(StringComparer.Ordinal)
    {
        ["client"] = CompactionMode.Client,
        ["server"] = CompactionMode.Server,
        ["off"] = CompactionMode.Off,
    };

    private static readonly Dictionary<string, SessionMode> Modes = new(StringComparer.Ordinal)
    {
        ["plan"] = SessionMode.Plan,
        ["default"] = SessionMode.Default,
        ["auto-edit"] = SessionMode.AutoEdit,
        ["auto"] = SessionMode.Auto,
    };

    private static readonly Dictionary<string, bool> Booleans = new(StringComparer.Ordinal)
    {
        ["true"] = true,
        ["false"] = false,
    };

    private sealed class Reader(IReadOnlyDictionary<string, string?> environment, IReadOnlyList<IReadOnlyDictionary<string, string>> files)
    {
        public List<string> Errors { get; } = [];

        /// <summary>Trimmed value from the environment or the first .env file that sets it; empty counts as not set.</summary>
        public string? Value(string key)
        {
            if (environment.TryGetValue(key, out var fromEnvironment) && !string.IsNullOrWhiteSpace(fromEnvironment))
            {
                return fromEnvironment.Trim();
            }

            foreach (var file in files)
            {
                if (file.TryGetValue(key, out var fromFile) && !string.IsNullOrWhiteSpace(fromFile))
                {
                    return fromFile.Trim();
                }
            }

            return null;
        }

        public T Choice<T>(string key, T fallback, IReadOnlyDictionary<string, T> allowed)
        {
            var value = Value(key);
            if (value is null)
            {
                return fallback;
            }

            if (allowed.TryGetValue(value.ToLowerInvariant(), out var choice))
            {
                return choice;
            }

            Errors.Add($"{key}: «{value}» ist ungültig (erlaubt: {string.Join(", ", allowed.Keys)}).");
            return fallback;
        }

        /// <summary>Comma-separated names, each one of <paramref name="allowed"/>; empty means none.</summary>
        public IReadOnlySet<string> ToolList(string key, IReadOnlyList<string> allowed)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in (Value(key) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (allowed.Contains(name, StringComparer.Ordinal))
                {
                    names.Add(name);
                }
                else
                {
                    Errors.Add($"{key}: «{name}» lässt sich nicht ausschalten (erlaubt: {string.Join(", ", allowed)}).");
                }
            }

            return names.Count == 0 ? WerkbankSettings.NoTools : names;
        }

        public int PositiveInt(string key, int fallback)
        {
            var value = Value(key);
            if (value is null)
            {
                return fallback;
            }

            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
            {
                return number;
            }

            Errors.Add($"{key}: «{value}» ist keine positive ganze Zahl.");
            return fallback;
        }
    }
}
