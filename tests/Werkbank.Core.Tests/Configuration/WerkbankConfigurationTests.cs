using Werkbank.Core.Configuration;

namespace Werkbank.Core.Tests.Configuration;

public sealed class WerkbankConfigurationTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-config-");

    public void Dispose() => root.Delete(recursive: true);

    [Fact]
    public void Defaults_match_plan_section_9()
    {
        var settings = Load([]).Settings!;

        Assert.Equal(LlmBackend.ClaudeCode, settings.Backend);
        Assert.Equal("claude", settings.ClaudeExecutable);
        Assert.Equal("claude-sonnet-5-5", settings.Model);
        Assert.Equal("claude-sonnet-5-5", settings.CompactModel);
        Assert.Equal(Effort.Medium, settings.Effort);
        Assert.Equal(CompactionMode.Client, settings.Compaction);
        Assert.Equal(150_000, settings.CompactThresholdTokens);
        Assert.Equal(SessionMode.Default, settings.DefaultMode);
        Assert.True(settings.RefusalFallback);
        Assert.Equal(2048, settings.WorkspaceMaxMb);
        Assert.Equal(3, settings.BenchRepeats);
        Assert.False(settings.HasApiKey);
        Assert.Empty(settings.DisabledTools);
        Assert.True(settings.PromptCaching);
    }

    [Fact]
    public void Ablations_leave_out_tools_and_prompt_caching()
    {
        var settings = Load([("WERKBANK_DISABLED_TOOLS", " edit_file, todo_write "), ("WERKBANK_PROMPT_CACHING", "false")]).Settings!;

        Assert.Equal(["edit_file", "todo_write"], settings.DisabledTools.Order(StringComparer.Ordinal));
        Assert.False(settings.PromptCaching);
    }

    [Theory]
    [InlineData("run_command")]
    [InlineData("read_file")]
    [InlineData("Edit_File")]
    public void Only_the_edit_and_planning_tools_can_be_left_out(string tool)
    {
        var result = Load([("WERKBANK_DISABLED_TOOLS", $"edit_file,{tool}")]);

        Assert.Equal([$"WERKBANK_DISABLED_TOOLS: «{tool}» lässt sich nicht ausschalten (erlaubt: edit_file, todo_write)."], result.Errors);
    }

    [Fact]
    public void Defaults_equal_the_values_in_env_example()
    {
        var example = FindRepositoryFile(".env.example");

        var fromExample = WerkbankConfiguration.Load(new Dictionary<string, string?>(), [example]).Settings!;

        Assert.Equal(Load([]).Settings, fromExample);
    }

    [Fact]
    public void Reads_values_and_accepts_every_documented_choice()
    {
        var settings = Load(
        [
            ("WERKBANK_LLM_BACKEND", "api"),
            ("ANTHROPIC_API_KEY", "sk-ant-test"),
            ("WERKBANK_EFFORT", "xhigh"),
            ("WERKBANK_COMPACTION", "server"),
            ("WERKBANK_COMPACT_THRESHOLD_TOKENS", "60000"),
            ("WERKBANK_DEFAULT_MODE", "auto-edit"),
            ("WERKBANK_REFUSAL_FALLBACK", "false"),
            ("BENCH_REPEATS", "5"),
            ("BENCH_WORK_DIR", "/tmp/bench"),
        ]).Settings!;

        Assert.Equal(LlmBackend.Api, settings.Backend);
        Assert.True(settings.HasApiKey);
        Assert.Equal(Effort.XHigh, settings.Effort);
        Assert.Equal(CompactionMode.Server, settings.Compaction);
        Assert.Equal(60_000, settings.CompactThresholdTokens);
        Assert.Equal(SessionMode.AutoEdit, settings.DefaultMode);
        Assert.False(settings.RefusalFallback);
        Assert.Equal(5, settings.BenchRepeats);
        Assert.Equal("/tmp/bench", settings.BenchWorkDir);
    }

    [Fact]
    public void Environment_variables_win_over_env_files()
    {
        var file = WriteEnvFile("repo", "WERKBANK_MODEL=claude-opus-5-5\nWERKBANK_EFFORT=high\n");

        var settings = WerkbankConfiguration.Load(Environment(("WERKBANK_MODEL", "claude-haiku-5-5")), [file]).Settings!;

        Assert.Equal("claude-haiku-5-5", settings.Model);
        Assert.Equal(Effort.High, settings.Effort);
    }

    [Fact]
    public void The_first_env_file_wins_over_later_ones()
    {
        var repo = WriteEnvFile("repo", "WERKBANK_MODEL=claude-opus-5-5\n");
        var user = WriteEnvFile("user", "WERKBANK_MODEL=claude-haiku-5-5\nWERKBANK_EFFORT=low\n");

        var result = WerkbankConfiguration.Load(Environment(), [repo, user]);

        Assert.Equal("claude-opus-5-5", result.Settings!.Model);
        Assert.Equal(Effort.Low, result.Settings.Effort);
        Assert.Equal([repo, user], result.LoadedFiles);
    }

    [Fact]
    public void An_empty_value_counts_as_not_set()
    {
        var file = WriteEnvFile("repo", "WERKBANK_MODEL=claude-opus-5-5\n");

        var settings = WerkbankConfiguration.Load(Environment(("WERKBANK_MODEL", "  "), ("WERKBANK_EFFORT", "")), [file]).Settings!;

        Assert.Equal("claude-opus-5-5", settings.Model);
        Assert.Equal(Effort.Medium, settings.Effort);
    }

    [Fact]
    public void Missing_env_files_are_skipped()
    {
        var result = WerkbankConfiguration.Load(Environment(), [Path.Combine(root.FullName, "missing", ".env")]);

        Assert.True(result.IsValid);
        Assert.Empty(result.LoadedFiles);
    }

    [Theory]
    [InlineData("WERKBANK_LLM_BACKEND", "openai", "WERKBANK_LLM_BACKEND: «openai» ist ungültig (erlaubt: claude-code, api, replay).")]
    [InlineData("WERKBANK_EFFORT", "extreme", "WERKBANK_EFFORT: «extreme» ist ungültig (erlaubt: low, medium, high, xhigh, max).")]
    [InlineData("WERKBANK_DEFAULT_MODE", "yolo", "WERKBANK_DEFAULT_MODE: «yolo» ist ungültig (erlaubt: plan, default, auto-edit, auto).")]
    [InlineData("WERKBANK_COMPACTION", "smart", "WERKBANK_COMPACTION: «smart» ist ungültig (erlaubt: client, server, off).")]
    [InlineData("WERKBANK_REFUSAL_FALLBACK", "ja", "WERKBANK_REFUSAL_FALLBACK: «ja» ist ungültig (erlaubt: true, false).")]
    [InlineData("WERKBANK_COMPACT_THRESHOLD_TOKENS", "70%", "WERKBANK_COMPACT_THRESHOLD_TOKENS: «70%» ist keine positive ganze Zahl.")]
    [InlineData("BENCH_REPEATS", "0", "BENCH_REPEATS: «0» ist keine positive ganze Zahl.")]
    public void Invalid_values_are_reported_with_the_allowed_ones(string key, string value, string message)
    {
        var result = Load([(key, value)]);

        Assert.False(result.IsValid);
        Assert.Equal([message], result.Errors);
    }

    [Theory]
    [InlineData("claude-code", "150000", "WERKBANK_COMPACTION=server braucht WERKBANK_LLM_BACKEND=api.")]
    [InlineData("api", "49999", "WERKBANK_COMPACTION=server braucht WERKBANK_COMPACT_THRESHOLD_TOKENS von mindestens 50000.")]
    public void Server_compaction_needs_the_api_and_the_minimum_threshold(string backend, string threshold, string message)
    {
        var result = Load([("WERKBANK_LLM_BACKEND", backend), ("WERKBANK_COMPACTION", "server"), ("WERKBANK_COMPACT_THRESHOLD_TOKENS", threshold)]);

        Assert.Equal([message], result.Errors);
    }

    [Fact]
    public void Client_compaction_allows_a_small_threshold()
    {
        Assert.True(Load([("WERKBANK_COMPACTION", "client"), ("WERKBANK_COMPACT_THRESHOLD_TOKENS", "20000")]).IsValid);
    }

    [Fact]
    public void All_errors_are_reported_at_once()
    {
        var result = Load([("WERKBANK_LLM_BACKEND", "x"), ("BENCH_REPEATS", "-1")]);

        Assert.Equal(2, result.Errors.Count);
    }

    [Fact]
    public void Default_env_files_are_the_repository_and_the_user_file()
    {
        var repository = root.CreateSubdirectory("werkbank");
        File.WriteAllText(Path.Combine(repository.FullName, WerkbankConfiguration.SolutionFileName), "<Solution />");
        var binaries = repository.CreateSubdirectory(Path.Combine("src", "Werkbank.Cli", "bin", "Debug", "net10.0"));
        var home = root.CreateSubdirectory("home");

        var files = WerkbankConfiguration.DefaultEnvFiles(home.FullName, binaries.FullName);

        Assert.Equal([Path.Combine(repository.FullName, ".env"), Path.Combine(home.FullName, ".werkbank", ".env")], files);
    }

    [Fact]
    public void Env_files_of_the_current_directory_or_a_workspace_are_never_read()
    {
        // An installed tool runs outside the Werkbank repository; a workspace with its own .env must not configure it.
        var workspace = root.CreateSubdirectory("some-repo");
        File.WriteAllText(Path.Combine(workspace.FullName, ".env"), "WERKBANK_DEFAULT_MODE=auto\nANTHROPIC_API_KEY=sk-ant-foreign\n");
        var toolDirectory = root.CreateSubdirectory(Path.Combine("tools", "werkbank"));
        var home = root.CreateSubdirectory("home");

        // DefaultEnvFiles has no notion of a current directory; the workspace .env is never among the candidates.
        var files = WerkbankConfiguration.DefaultEnvFiles(home.FullName, toolDirectory.FullName);
        var settings = WerkbankConfiguration.Load(Environment(), files).Settings!;

        Assert.Equal([Path.Combine(home.FullName, ".werkbank", ".env")], files);
        Assert.DoesNotContain(files, file => file.StartsWith(workspace.FullName, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(SessionMode.Default, settings.DefaultMode);
        Assert.False(settings.HasApiKey);
    }

    private static ConfigurationResult Load((string Key, string Value)[] variables) =>
        WerkbankConfiguration.Load(Environment(variables), []);

    private static Dictionary<string, string?> Environment(params (string Key, string Value)[] variables) =>
        variables.ToDictionary(pair => pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal);

    private string WriteEnvFile(string folder, string content)
    {
        var directory = root.CreateSubdirectory(folder);
        var path = Path.Combine(directory.FullName, ".env");
        File.WriteAllText(path, content);
        return path;
    }

    private static string FindRepositoryFile(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, WerkbankConfiguration.SolutionFileName)))
            {
                return Path.Combine(directory.FullName, name);
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
