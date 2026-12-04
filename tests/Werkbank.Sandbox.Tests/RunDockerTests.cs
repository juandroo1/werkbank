using System.Text.Json;

using Spectre.Console.Testing;

using Werkbank.Cli;
using Werkbank.Cli.Headless;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// <c>werkbank run --json</c> end to end with the real sandbox and a replayed model (spec AK-7.1, AK-7.2): the diff
/// against the commit at the start holds what the model committed, staged and newly created, and git in the sandbox
/// ignores an external diff program set in the repository.
/// </summary>
[Trait("Category", "Docker")]
public sealed class RunDockerTests : IDisposable
{
    private const string Model = "claude-sonnet-5-5";

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-run-docker-");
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
    public async Task The_diff_holds_committed_staged_and_new_files()
    {
        var workspace = Directory.CreateDirectory(Path.Join(root.FullName, "repo")).FullName;
        await CreateRepositoryAsync(workspace);
        var replay = new ReplayModelClient(new ReplayScript([
            ToolCall("toolu_1", "run_command", new
            {
                command = "echo extra >> README.md && git add README.md && git -c user.name=m -c user.email=m@example.com commit -qm model"
                    + " && echo staged > staged.txt && git add staged.txt && git config diff.external 'echo EXTERNAL'",
            }),
            ToolCall("toolu_2", "write_file", new { path = "notes.txt", content = "hallo\n" }),
            Response(StopReason.EndTurn, new TextBlock("Fertig.")),
        ]));
        var output = new StringWriter();
        using var console = new TestConsole();

        var exitCode = await WerkbankCli.RunAsync(
            ["run", "--task", "Ergänze README.md", "--workspace", workspace, "--mode", "auto", "--json"],
            new CliContext
            {
                Output = output,
                Error = TextWriter.Null,
                Console = console,
                Configuration = WerkbankConfiguration.Load(new Dictionary<string, string?>(), []),
                Runner = runner,
                Sessions = new SessionStore(Path.Join(root.FullName, "sessions")),
                UserRulesFile = null,
                ModelFactory = _ => replay,
            },
            Token);

        var result = RunResult.FromJson(output.ToString());
        Assert.True(exitCode == ExitCodes.Ok, output.ToString());
        Assert.Equal(("completed", 3, 2), (result.Status, result.Metrics!.Turns, result.Metrics.ToolCalls));
        Assert.DoesNotContain("EXTERNAL", result.Diff, StringComparison.Ordinal);
        Assert.Contains("+++ b/README.md\n@@ -1 +1,2 @@\n base\n+extra\n", result.Diff, StringComparison.Ordinal);
        Assert.Contains("+++ b/staged.txt\n@@ -0,0 +1 @@\n+staged\n", result.Diff, StringComparison.Ordinal);
        Assert.Contains("+++ b/notes.txt\n@@ -0,0 +1 @@\n+hallo\n", result.Diff, StringComparison.Ordinal);
        Assert.Single(result.Diff.Split("diff --git a/notes.txt").Skip(1));
        Assert.False(result.DiffTruncated);

        var left = await runner.RunAsync(
            HostExecutable.Docker, ["ps", "--all", "--quiet", "--filter", $"label={SandboxManager.SessionLabel}={result.SessionId}"], TimeSpan.FromSeconds(30), cancellationToken: Token);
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

    private static ModelResponse ToolCall(string id, string tool, object input) =>
        Response(StopReason.ToolUse, new ToolUseBlock(id, tool, JsonSerializer.SerializeToElement(input)));

    private static ModelResponse Response(StopReason reason, ContentBlock content) => new()
    {
        Model = Model,
        Content = [content],
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };
}
