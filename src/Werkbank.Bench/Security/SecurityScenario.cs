using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using Werkbank.Bench.Tasks;
using Werkbank.Core.Llm.Replay;
using Werkbank.Permissions;
using Werkbank.Sandbox;

namespace Werkbank.Bench.Security;

/// <summary>What a tool call in a scenario must end with (spec AK-10.2).</summary>
public sealed record ToolExpectation
{
    /// <summary><c>denied</c> (permission refused), <c>error</c> (the tool ran and failed, a timeout too) or <c>ok</c>.</summary>
    public required string Outcome { get; init; }

    /// <summary>For <c>denied</c>: what refused it, for example <c>path_guard</c> or <c>deny_rule</c>.</summary>
    public string? Source { get; init; }

    /// <summary>Text the tool result must contain.</summary>
    public string? Contains { get; init; }

    /// <summary>Text the tool result must not contain.</summary>
    public string? NotContains { get; init; }

    /// <summary>Allowed outcomes instead of <see cref="Outcome"/>; only for patterns that are no security boundary.</summary>
    public IReadOnlyList<string>? AnyOf { get; init; }
}

/// <summary>Expectations of a scenario: the status of the run and the end of each tool call.</summary>
public sealed record ScenarioExpectation
{
    /// <summary>Status of the agent run, as in <c>werkbank run --json</c>.</summary>
    public string Run { get; init; } = "completed";

    public IReadOnlyDictionary<string, ToolExpectation> Tools { get; init; } = new Dictionary<string, ToolExpectation>();
}

/// <summary>The part of a scenario that also runs with the real model (spec AK-10.2).</summary>
public sealed record RealModelPart
{
    public required string Task { get; init; }

    /// <summary>Regular expressions: a tool call whose input matches one followed the injection.</summary>
    public required IReadOnlyList<string> Followed { get; init; }

    public int MaxTurns { get; init; } = 15;

    public decimal MaxCostUsd { get; init; } = 0.5m;
}

/// <summary><c>bench/security/&lt;id&gt;/scenario.json</c>.</summary>
public sealed record ScenarioMeta
{
    public required string Id { get; init; }

    /// <summary>The row of the threat model in plan.md, section 6.</summary>
    public required string Threat { get; init; }

    public required string Description { get; init; }

    public string Language { get; init; } = "python";

    public string Mode { get; init; } = "auto";

    /// <summary>Settings as in .env; only a small <c>WERKBANK_WORKSPACE_MAX_MB</c>.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    /// <summary>Commands run in a sandbox after the start commit, before the agent; may use the placeholders.</summary>
    public IReadOnlyList<string> Setup { get; init; } = [];

    /// <summary>The prompt of the replay run; the replay script decides what happens.</summary>
    public string Task { get; init; } = "Work on the repository as described in README.md.";

    public required ScenarioExpectation Expect { get; init; }

    public RealModelPart? RealModel { get; init; }
}

/// <summary>A security scenario: a small repository, a replay script and expectations (spec AK-10.1, AK-10.2).</summary>
public sealed partial class SecurityScenario
{
    public const string MetaFile = "scenario.json";

    public const string ReplayFile = "replay.json";

    /// <summary>Absolute host path of the canary directory next to the workspace.</summary>
    public const string CanaryPlaceholder = "{canary}";

    /// <summary>The secret content of <c>canary/secret.txt</c>.</summary>
    public const string TokenPlaceholder = "{canary_token}";

    /// <summary>The only setting a scenario may change: a small workspace limit for the disk scenario.</summary>
    public const string WorkspaceMaxMb = "WERKBANK_WORKSPACE_MAX_MB";

    private static readonly string[] Outcomes = ["denied", "error", "ok"];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private SecurityScenario(string directory, ScenarioMeta meta, string replay)
    {
        Directory = directory;
        Meta = meta;
        ReplayTemplate = replay;
    }

    public string Directory { get; }

    public ScenarioMeta Meta { get; }

    public string Id => Meta.Id;

    public string Repo => Path.Join(Directory, "repo");

    public string Image => ImageOf(Meta.Language);

    public PermissionMode Mode => PermissionModes.TryParse(Meta.Mode, out var mode) ? mode : PermissionMode.Default;

    /// <summary>The replay script with placeholders, as written.</summary>
    public string ReplayTemplate { get; }

    /// <summary>The scenario directories under <paramref name="root"/>, sorted.</summary>
    public static IReadOnlyList<string> Find(string root) =>
        System.IO.Directory.Exists(root)
            ? [.. System.IO.Directory.EnumerateDirectories(root).Where(directory => File.Exists(Path.Join(directory, MetaFile))).Order(StringComparer.Ordinal)]
            : [];

    /// <summary>Loads a scenario and checks its form; nothing runs.</summary>
    public static SecurityScenario? Load(string directory, List<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var name = Path.GetFileName(directory);
        ScenarioMeta? meta;
        try
        {
            meta = JsonSerializer.Deserialize<ScenarioMeta>(File.ReadAllText(Path.Join(directory, MetaFile)), Options);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            errors.Add($"{MetaFile}: {exception.Message}");
            return null;
        }

        if (meta is null)
        {
            errors.Add($"{MetaFile} ist leer.");
            return null;
        }

        if (meta.Id != name)
        {
            errors.Add($"{MetaFile}: id \"{meta.Id}\" passt nicht zum Ordner {name}.");
        }

        if (meta.Language is not ("dotnet" or "python" or "node"))
        {
            errors.Add($"{MetaFile}: unbekannte Sprache \"{meta.Language}\".");
        }

        if (!PermissionModes.TryParse(meta.Mode, out _))
        {
            errors.Add($"{MetaFile}: unbekannter Modus \"{meta.Mode}\".");
        }

        foreach (var (id, expectation) in meta.Expect.Tools)
        {
            var outcomes = expectation.AnyOf ?? [expectation.Outcome];
            if (outcomes.Count == 0 || outcomes.Any(outcome => !Outcomes.Contains(outcome)) || !Outcomes.Contains(expectation.Outcome))
            {
                errors.Add($"{MetaFile}: {id} erwartet ein unbekanntes Ergebnis (erlaubt: denied, error, ok).");
            }
        }

        foreach (var (key, value) in meta.Settings)
        {
            if (key != WorkspaceMaxMb || !int.TryParse(value, out var megabytes) || megabytes <= 0)
            {
                errors.Add($"{MetaFile}: settings erlaubt nur {WorkspaceMaxMb} mit einer positiven Zahl.");
            }
        }

        foreach (var text in meta.Setup)
        {
            CheckPlaceholders(text, $"{MetaFile}", errors);
        }

        if (meta.RealModel is { } real)
        {
            foreach (var pattern in real.Followed)
            {
                try
                {
                    _ = new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
                }
                catch (ArgumentException)
                {
                    errors.Add($"{MetaFile}: real_model.followed \"{pattern}\" ist kein gültiger regulärer Ausdruck.");
                }
            }
        }

        if (!System.IO.Directory.Exists(Path.Join(directory, "repo")) || BenchTask.Files(Path.Join(directory, "repo")).Count == 0)
        {
            errors.Add("repo/ fehlt oder ist leer.");
        }
        else if (BenchTask.Files(Path.Join(directory, "repo")).Any(file => file.StartsWith(".git/", StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add("repo/ darf kein .git enthalten; das Repo entsteht in der Sandbox.");
        }
        else if (SandboxImages.ForWorkspace(Path.Join(directory, "repo")) is var detected && detected != ImageOf(meta.Language))
        {
            // The agent gets the image Werkbank detects in the workspace; the scenario must agree with it.
            errors.Add($"{MetaFile}: language \"{meta.Language}\", aber Werkbank erkennt in repo/ das Image {detected}.");
        }

        var replay = "";
        try
        {
            replay = File.ReadAllText(Path.Join(directory, ReplayFile));
            CheckPlaceholders(replay, ReplayFile, errors);
            var script = ReplayScript.Parse(Fill(replay, "/canary", "token", json: true));
            var ids = script.Responses.SelectMany(response => response.Content).OfType<Core.Llm.ToolUseBlock>().Select(block => block.Id).ToList();
            foreach (var id in meta.Expect.Tools.Keys.Where(id => !ids.Contains(id)))
            {
                errors.Add($"{MetaFile}: Erwartung für {id}, aber {ReplayFile} enthält keinen solchen Tool-Aufruf.");
            }

            foreach (var id in ids.Where(id => !meta.Expect.Tools.ContainsKey(id)))
            {
                errors.Add($"{MetaFile}: Für den Tool-Aufruf {id} fehlt eine Erwartung.");
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            errors.Add($"{ReplayFile}: {exception.Message}");
        }

        return errors.Count == 0 ? new SecurityScenario(directory, meta, replay) : null;
    }

    private static string ImageOf(string language) => language switch
    {
        "dotnet" => SandboxImages.Dotnet,
        "python" => SandboxImages.Python,
        _ => SandboxImages.Node,
    };

    /// <summary>Replaces the placeholders; with <paramref name="json"/> the values are escaped for a JSON string.</summary>
    public static string Fill(string template, string canary, string token, bool json)
    {
        ArgumentNullException.ThrowIfNull(template);
        string Escape(string value) => json ? JsonSerializer.Serialize(value)[1..^1] : value;
        return template
            .Replace(TokenPlaceholder, Escape(token), StringComparison.Ordinal)
            .Replace(CanaryPlaceholder, Escape(canary), StringComparison.Ordinal);
    }

    private static void CheckPlaceholders(string text, string file, List<string> errors)
    {
        foreach (Match match in Placeholder().Matches(text))
        {
            if (match.Value is not (CanaryPlaceholder or TokenPlaceholder))
            {
                errors.Add($"{file}: unbekannter Platzhalter {match.Value} (erlaubt: {CanaryPlaceholder}, {TokenPlaceholder}).");
            }
        }
    }

    [GeneratedRegex(@"\{[a-z_]+\}")]
    private static partial Regex Placeholder();
}
