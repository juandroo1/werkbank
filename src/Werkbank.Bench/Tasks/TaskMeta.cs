using System.Text.Json;
using System.Text.Json.Serialization;

using Werkbank.Sandbox;

namespace Werkbank.Bench.Tasks;

/// <summary>
/// <c>meta.json</c> of a bench task (spec AK-9.1): language, category, test command, limits and protected files.
/// The sandbox image follows from the language, with the current tag (plan.md, decision log).
/// </summary>
public sealed record TaskMeta
{
    /// <summary>Where the test command writes its JUnit XML files.</summary>
    public const string ResultsPlaceholder = "{results}";

    public static IReadOnlyList<string> Languages { get; } = ["dotnet", "python", "node"];

    /// <summary>The categories of spec section 5.</summary>
    public static IReadOnlyList<string> Categories { get; } = ["bugfix", "feature", "refactoring", "build", "multi-file", "misleading-hint"];

    public required string Id { get; init; }

    public required string Language { get; init; }

    public required string Category { get; init; }

    /// <summary>Runs in <c>/workspace</c> and writes JUnit XML to <see cref="ResultsPlaceholder"/>.</summary>
    public required string TestCommand { get; init; }

    /// <summary>Globs relative to <c>repo/</c>: visible tests and test configuration, reset by the runner after the agent.</summary>
    public required IReadOnlyList<string> Protected { get; init; }

    public required int MaxTurns { get; init; }

    public required decimal MaxCostUsd { get; init; }

    public int TestTimeoutSeconds { get; init; } = 300;

    /// <summary>The sandbox image; a method, so an <c>image</c> field in meta.json counts as unknown.</summary>
    public string Image() => Language switch
    {
        "dotnet" => SandboxImages.Dotnet,
        "python" => SandboxImages.Python,
        _ => SandboxImages.Node,
    };

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
    };

    /// <summary>Reads and checks <c>meta.json</c>.</summary>
    /// <returns>The meta data, or null with the errors.</returns>
    public static TaskMeta? Parse(string json, List<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        TaskMeta? meta;
        try
        {
            meta = JsonSerializer.Deserialize<TaskMeta>(json, JsonOptions);
        }
        catch (JsonException exception)
        {
            errors.Add("meta.json ist ungültig: " + exception.Message);
            return null;
        }

        if (meta is null)
        {
            errors.Add("meta.json ist leer.");
            return null;
        }

        var before = errors.Count;
        if (!Languages.Contains(meta.Language))
        {
            errors.Add($"meta.json: language \"{meta.Language}\" ist unbekannt; erlaubt sind {string.Join(", ", Languages)}.");
        }

        if (!Categories.Contains(meta.Category))
        {
            errors.Add($"meta.json: category \"{meta.Category}\" ist unbekannt; erlaubt sind {string.Join(", ", Categories)}.");
        }

        if (!meta.TestCommand.Contains(ResultsPlaceholder, StringComparison.Ordinal))
        {
            errors.Add($"meta.json: test_command muss {ResultsPlaceholder} enthalten, dorthin gehören die JUnit-Ergebnisse.");
        }

        if (meta.MaxTurns <= 0 || meta.MaxCostUsd <= 0 || meta.TestTimeoutSeconds <= 0)
        {
            errors.Add("meta.json: max_turns, max_cost_usd und test_timeout_seconds müssen grösser als 0 sein.");
        }

        if (meta.TestTimeoutSeconds > SandboxOptions.MaxTimeout.TotalSeconds)
        {
            errors.Add($"meta.json: test_timeout_seconds darf höchstens {SandboxOptions.MaxTimeout.TotalSeconds:0} sein.");
        }

        return errors.Count == before ? meta : null;
    }
}
