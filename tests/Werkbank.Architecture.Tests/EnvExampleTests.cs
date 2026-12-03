using System.Text.RegularExpressions;

namespace Werkbank.Architecture.Tests;

/// <summary>.env.example lists every setting from plan.md, section 9, and carries no secret.</summary>
public partial class EnvExampleTests
{
    [Fact]
    public void Lists_every_variable_from_the_plan()
    {
        var planned = PlannedVariables();
        var example = EnvFile.Parse(Repository.ReadText(".env.example"));

        Assert.NotEmpty(planned);
        Assert.Empty(EnvFile.Missing(planned, example));
    }

    [Fact]
    public void Lists_no_variable_beyond_the_plan()
    {
        var planned = PlannedVariables();
        var example = EnvFile.Parse(Repository.ReadText(".env.example"));

        Assert.Empty(example.Keys.Except(planned, StringComparer.Ordinal));
    }

    [Fact]
    public void Carries_no_secret()
    {
        var example = EnvFile.Parse(Repository.ReadText(".env.example"));

        Assert.Empty(EnvFile.Secrets(example));
    }

    [Fact]
    public void Missing_variables_are_reported()
    {
        var example = EnvFile.Parse("WERKBANK_MODEL=claude-sonnet-5-5\n# BENCH_REPEATS=3\n");

        Assert.Equal(["ANTHROPIC_API_KEY", "BENCH_REPEATS"], EnvFile.Missing(["WERKBANK_MODEL", "ANTHROPIC_API_KEY", "BENCH_REPEATS"], example));
    }

    [Theory]
    [InlineData("ANTHROPIC_API_KEY=abc123")]
    [InlineData("WERKBANK_MODEL_PRICES=sk-ant-api03-xyz")]
    [InlineData("ANTHROPIC_API_KEY = \"x\"")]
    public void A_filled_key_or_secret_value_is_detected(string line)
    {
        var example = EnvFile.Parse(line);

        Assert.NotEmpty(EnvFile.Secrets(example));
    }

    [Fact]
    public void Comments_and_blank_lines_are_ignored()
    {
        var example = EnvFile.Parse("# ANTHROPIC_API_KEY=sk-ant-commented\n\nANTHROPIC_API_KEY=\n");

        Assert.Empty(EnvFile.Secrets(example));
        Assert.Equal(["ANTHROPIC_API_KEY"], example.Keys);
    }

    private static List<string> PlannedVariables()
    {
        var plan = Repository.ReadText("specs/001-werkbank/plan.md");
        var start = plan.IndexOf("## 9. Konfiguration", StringComparison.Ordinal);
        var end = plan.IndexOf("## 10.", StringComparison.Ordinal);
        var block = CodeBlock().Match(plan[start..end]).Groups[1].Value;

        return [.. EnvFile.Parse(block).Keys];
    }

    [GeneratedRegex("```\\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();
}

/// <summary>Minimal reader for .env files: KEY=value lines, # comments.</summary>
internal static class EnvFile
{
    private static readonly string[] SecretKeys = ["ANTHROPIC_API_KEY"];

    public static Dictionary<string, string> Parse(string text) =>
        text.ReplaceLineEndings("\n")
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0].Trim(), parts => parts.Length > 1 ? parts[1].Trim() : "", StringComparer.Ordinal);

    public static List<string> Missing(IEnumerable<string> planned, IReadOnlyDictionary<string, string> example) =>
        [.. planned.Where(key => !example.ContainsKey(key))];

    /// <summary>Keys that hold a secret: a filled secret key or any value that looks like an Anthropic key.</summary>
    public static List<string> Secrets(IReadOnlyDictionary<string, string> example) =>
        [.. example
            .Where(pair => (SecretKeys.Contains(pair.Key) && pair.Value.Length > 0)
                || pair.Value.Contains("sk-ant-", StringComparison.Ordinal))
            .Select(pair => pair.Key)];
}
