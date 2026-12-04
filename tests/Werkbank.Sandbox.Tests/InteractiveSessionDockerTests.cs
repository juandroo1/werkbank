using System.Text.Json;

using Spectre.Console.Testing;

using Werkbank.Cli;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// The interactive session end to end with the real sandbox and a replayed model (spec AK-1.2, AK-1.4): file change,
/// command with output and exit code, git summary from the sandbox, container removed at the end.
/// </summary>
[Trait("Category", "Docker")]
public sealed class InteractiveSessionDockerTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-session-docker-");
    private readonly ProcessRunner runner = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        // Git writes its objects read-only; on Windows that blocks deleting them.
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        root.Delete(recursive: true);
    }

    [Fact]
    public async Task A_session_changes_files_runs_a_command_and_summarizes_with_git_from_the_sandbox()
    {
        var workspace = Directory.CreateDirectory(Path.Join(root.FullName, "repo")).FullName;
        await CreateRepositoryAsync(workspace);
        using var console = new TestConsole();
        console.Interactive();
        console.Width(160);
        console.Input.PushTextWithEnter("n");
        console.Input.PushTextWithEnter("Ergänze README.md und leg notes.txt an");
        var replay = new ReplayModelClient(new ReplayScript([
            ToolCall("toolu_1", "run_command", new { command = "echo extra >> README.md && cat README.md" }),
            ToolCall("toolu_2", "write_file", new { path = "notes.txt", content = "hallo\n" }),
            new ModelResponse
            {
                Model = Model,
                Content = [new TextBlock("Fertig.")],
                StopReason = StopReason.EndTurn,
                Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
            },
        ]));
        var sessions = new SessionStore(Path.Join(root.FullName, "sessions"));

        var exitCode = await WerkbankCli.RunAsync(
            ["--workspace", workspace],
            new CliContext
            {
                Output = TextWriter.Null,
                Error = TextWriter.Null,
                Console = console,
                Configuration = WerkbankConfiguration.Load(new Dictionary<string, string?> { ["WERKBANK_DEFAULT_MODE"] = "auto" }, []),
                Runner = runner,
                Sessions = sessions,
                UserRulesFile = null,
                ModelFactory = _ => replay,
            },
            Token);

        var screen = console.Output;
        Assert.True(exitCode == ExitCodes.Ok, screen);
        Assert.Contains("▸ run_command echo extra >> README.md && cat README.md\nbase\nextra\nExit-Code 0 · ", screen, StringComparison.Ordinal);
        Assert.Contains("Neue Datei: notes.txt", screen, StringComparison.Ordinal);
        Assert.Contains(" README.md | 1 +", screen, StringComparison.Ordinal);
        Assert.Contains("Neue Dateien:\n notes.txt", screen, StringComparison.Ordinal);
        Assert.Equal("hallo\n", File.ReadAllText(Path.Join(workspace, "notes.txt")));

        var sessionId = Path.GetFileNameWithoutExtension(Assert.Single(Directory.GetFiles(Path.Join(root.FullName, "sessions"), "*.jsonl")));
        var left = await runner.RunAsync(
            HostExecutable.Docker, ["ps", "--all", "--quiet", "--filter", $"label={SandboxManager.SessionLabel}={sessionId}"], TimeSpan.FromSeconds(30), cancellationToken: Token);
        Assert.Equal("", left.Stdout.Trim());
    }

    /// <summary>A repository with one commit, made inside a container: git never runs on the host.</summary>
    private async Task CreateRepositoryAsync(string workspace)
    {
        await using var setup = await new SandboxManager(runner).StartAsync(SessionId.New(), workspace, new SandboxOptions { Image = SandboxImages.Python }, Token);
        var result = await setup.RunAsync(
            "git init -q && echo base > README.md && git add README.md && git -c user.name=t -c user.email=t@example.com commit -qm init && git status --porcelain",
            TimeSpan.FromSeconds(60),
            cancellationToken: Token);
        Assert.Equal((CommandStatus.Completed, 0, ""), (result.Status, result.ExitCode, result.Output));
    }

    private static ModelResponse ToolCall(string id, string tool, object input) => new()
    {
        Model = Model,
        Content = [new ToolUseBlock(id, tool, JsonSerializer.SerializeToElement(input))],
        StopReason = StopReason.ToolUse,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };
}
