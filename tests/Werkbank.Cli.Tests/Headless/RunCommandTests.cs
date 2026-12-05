using Werkbank.Cli.Headless;
using Werkbank.Core.Llm;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;

using static Werkbank.Cli.Tests.SessionHarness;

namespace Werkbank.Cli.Tests.Headless;

public sealed class RunCommandTests : IDisposable
{
    private const string Head = "1111111111111111111111111111111111111111";
    private const string TrackedDiff = "diff --git a/alt.txt b/alt.txt\n--- a/alt.txt\n+++ b/alt.txt\n@@ -1 +1 @@\n-alt\n+neu\n";
    private const string NewFileDiff = "diff --git a/neu.txt b/neu.txt\nnew file mode 100644\n--- /dev/null\n+++ b/neu.txt\n@@ -0,0 +1 @@\n+hallo\n";

    private readonly SessionHarness session = new();

    public RunCommandTests()
    {
        // Headless needs no terminal.
        session.Console.Profile.Capabilities.Interactive = false;
        session.NewSandbox = () => Sandbox();
    }

    public void Dispose() => session.Dispose();

    [Fact]
    public async Task A_successful_run_writes_the_whole_result_as_json()
    {
        session.Replay(
            ToolCall("toolu_1", "write_file", new { path = "neu.txt", content = "hallo\n" }),
            Answer("Fertig: neu.txt angelegt."));

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Ok, exit);
        var result = Result();
        Assert.Equal(("completed", 0, "auto", Model), (result.Status, result.ExitCode, result.Mode, result.Model));
        Assert.Equal("Fertig: neu.txt angelegt.", result.Summary);
        Assert.Equal(session.SessionIds().Single(), result.SessionId);
        Assert.Equal(TrackedDiff + NewFileDiff, result.Diff);
        Assert.False(result.DiffTruncated);
        Assert.Null(result.Error);
        Assert.Null(result.Refusal);
        var metrics = Assert.IsType<RunMetrics>(result.Metrics);
        Assert.Equal((2, 1, 2_000L, 200L, 0), (metrics.Turns, metrics.ToolCalls, metrics.InputTokens, metrics.OutputTokens, metrics.Compactions));
        Assert.NotNull(metrics.CostUsd);
        Assert.Equal("hallo\n", File.ReadAllText(Path.Join(session.Workspace, "neu.txt")));
        Assert.True(session.Sandboxes.Single().Disposed);
        Assert.Contains("▸ write_file neu.txt", session.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_diff_starts_from_the_commit_at_the_start_and_adds_new_files_one_by_one()
    {
        session.Replay(Answer("Nichts zu tun."));

        await Run("--mode", "auto");

        Assert.Equal(
            [
                "rev-parse --show-toplevel",
                "rev-parse --verify -q HEAD",
                "diff --no-color --no-ext-diff --no-textconv " + Head,
                "ls-files --others --exclude-standard -z",
                "diff --no-index --no-color --no-ext-diff --no-textconv -- /dev/null neu.txt",
            ],
            session.Sandboxes.Single().Git);
    }

    [Fact]
    public async Task Without_a_commit_the_diff_starts_from_the_empty_tree()
    {
        session.NewSandbox = () =>
        {
            var sandbox = Sandbox();
            sandbox.GitAnswers["rev-parse --verify -q HEAD"] = new ProcessResult(1, "", "");
            sandbox.GitAnswers["diff --no-color --no-ext-diff --no-textconv " + SessionRuntime.EmptyTree] = new ProcessResult(0, TrackedDiff, "");
            return sandbox;
        };
        session.Replay(Answer("Fertig."));

        await Run("--mode", "auto");

        Assert.Equal(TrackedDiff + NewFileDiff, Result().Diff);
    }

    [Fact]
    public async Task A_large_diff_is_cut()
    {
        session.NewSandbox = () =>
        {
            var sandbox = Sandbox();
            sandbox.GitAnswers["diff --no-color --no-ext-diff --no-textconv " + Head] = new ProcessResult(0, new string('x', SessionRuntime.MaxDiffChars + 10), "");
            return sandbox;
        };
        session.Replay(Answer("Fertig."));

        await Run("--mode", "auto");

        var result = Result();
        Assert.True(result.DiffTruncated);
        Assert.Equal(SessionRuntime.MaxDiffChars, result.Diff.Length);
        Assert.DoesNotContain("--no-index", session.Sandboxes.Single().Git.Last(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("plan")]
    public async Task What_needs_approval_is_denied_without_asking(string mode)
    {
        var replay = session.Replay(
            ToolCall("toolu_1", "write_file", new { path = "neu.txt", content = "hallo\n" }),
            Answer("Ich darf nicht schreiben."));

        var exit = await Run("--mode", mode);

        Assert.Equal(ExitCodes.Ok, exit);
        Assert.False(File.Exists(Path.Join(session.Workspace, "neu.txt")));
        var denied = Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[1].Messages[^1].Content));
        Assert.True(denied.IsError);
        Assert.StartsWith("Denied", denied.Content, StringComparison.Ordinal);
        Assert.Equal("", session.Screen);
        Assert.Equal(mode, Result().Mode);
    }

    [Fact]
    public async Task The_model_learns_that_the_run_is_headless()
    {
        var replay = session.Replay(Answer("Fertig."));

        await Run("--mode", "default");

        var notice = replay.Requests[0].Messages[^1];
        Assert.Equal(ChatRole.System, notice.Role);
        Assert.Contains("This run is headless", Text(notice), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_mode_the_default_mode_of_the_configuration_applies()
    {
        session.Environment["WERKBANK_DEFAULT_MODE"] = "auto-edit";
        session.Replay(Answer("Fertig."));

        await Run();

        Assert.Equal("auto-edit", Result().Mode);
    }

    [Fact]
    public async Task Max_turns_aborts_with_exit_code_2()
    {
        session.Replay(ToolCall("toolu_1", "read_file", new { path = "a.txt" }), Answer("nie"));

        var exit = await Run("--mode", "auto", "--max-turns", "1");

        Assert.Equal(ExitCodes.Aborted, exit);
        Assert.Equal(("max_turns", 2), (Result().Status, Result().ExitCode));
    }

    [Fact]
    public async Task The_budget_aborts_with_exit_code_2()
    {
        var expensive = ToolCall("toolu_1", "read_file", new { path = "a.txt" }) with
        {
            Usage = [new ModelUsage(Model, new TokenUsage(0, 1_000_000, 0, 0))],
        };
        session.Replay(expensive, Answer("nie"));

        var exit = await Run("--mode", "auto", "--max-cost", "0.5");

        Assert.Equal(ExitCodes.Aborted, exit);
        Assert.Equal("budget", Result().Status);
    }

    [Fact]
    public async Task The_context_limit_aborts_with_exit_code_2()
    {
        session.Environment["WERKBANK_COMPACTION"] = "off";
        session.Environment["WERKBANK_COMPACT_THRESHOLD_TOKENS"] = "500";
        session.Replay(ToolCall("toolu_1", "read_file", new { path = "a.txt" }), Answer("nie"));

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Aborted, exit);
        var result = Result();
        Assert.Equal("context_limit", result.Status);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task A_refusal_has_its_own_status_and_exit_code_3()
    {
        session.Environment["WERKBANK_REFUSAL_FALLBACK"] = "false";
        session.Replay(Response(StopReason.Refusal) with { StopDetails = new StopDetails("cyber", "Das mache ich nicht.") });

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Refused, exit);
        var result = Result();
        Assert.Equal(("refused", 3), (result.Status, result.ExitCode));
        Assert.Equal(new RunRefusal("cyber", "Das mache ich nicht."), result.Refusal);
    }

    [Fact]
    public async Task A_model_error_has_exit_code_1()
    {
        session.Replay();

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Error, exit);
        var result = Result();
        Assert.Equal("error", result.Status);
        Assert.NotNull(result.Error);
        Assert.NotNull(result.SessionId);
        Assert.True(session.Sandboxes.Single().Disposed);
    }

    [Fact]
    public async Task Ctrl_c_cancels_the_run_and_still_writes_the_result()
    {
        session.ModelClient = new InterruptingModel(session.Interrupts);

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Aborted, exit);
        var result = Result();
        Assert.Equal("cancelled", result.Status);
        Assert.Equal(TrackedDiff + NewFileDiff, result.Diff);
        Assert.True(session.Sandboxes.Single().Disposed);
    }

    [Fact]
    public async Task Without_a_git_repo_the_result_is_an_error_without_a_session()
    {
        Directory.Delete(Path.Join(session.Workspace, ".git"));

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Error, exit);
        var result = Result();
        Assert.Equal(("error", 1, null, SessionRuntime.NotAGitRepo), (result.Status, result.ExitCode, result.SessionId, result.Error));
        Assert.Null(result.Metrics);
        Assert.Empty(session.SessionIds());
        Assert.Empty(session.Sandboxes);
        Assert.Contains(SessionRuntime.NotAGitRepo, session.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sandbox_that_does_not_start_is_an_error()
    {
        session.NewSandbox = () => throw new SandboxException("Docker läuft nicht.");
        session.Replay();

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Error, exit);
        Assert.Equal("Die Sandbox liess sich nicht starten: Docker läuft nicht.", Result().Error);
        Assert.Empty(session.SessionIds());
    }

    [Fact]
    public async Task A_workspace_that_is_no_repo_inside_the_sandbox_is_an_error_and_the_sandbox_is_removed()
    {
        session.NewSandbox = () => new FakeSandbox { TopLevel = "" };
        session.Replay();

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Error, exit);
        Assert.Equal(SessionRuntime.NotAGitRepo, Result().Error);
        Assert.True(session.Sandboxes.Single().Disposed);
    }

    [Fact]
    public async Task An_invalid_configuration_is_an_error_as_json()
    {
        session.Environment["WERKBANK_COMPACTION"] = "sometimes";

        var exit = await Run("--mode", "auto");

        Assert.Equal(ExitCodes.Error, exit);
        var result = Result();
        Assert.Equal("error", result.Status);
        Assert.Contains("WERKBANK_COMPACTION", result.Error, StringComparison.Ordinal);
        Assert.Empty(session.Sandboxes);
    }

    [Theory]
    [InlineData("--max-turns", "0", "--max-turns muss grösser als 0 sein.")]
    [InlineData("--max-cost", "-1", "--max-cost muss grösser als 0 sein.")]
    [InlineData("--mode", "yolo", "yolo")]
    public async Task Invalid_options_are_refused(string option, string value, string message)
    {
        var exit = await Run(option, value);

        Assert.Equal(ExitCodes.Error, exit);
        Assert.Contains(message, session.Error.ToString(), StringComparison.Ordinal);
        Assert.Empty(session.Sandboxes);
    }

    [Fact]
    public async Task The_task_is_required()
    {
        var exit = await session.RunAsync("run", "--workspace", session.Workspace);

        Assert.Equal(ExitCodes.Error, exit);
        Assert.Contains("--task", session.Error.ToString(), StringComparison.Ordinal);
        Assert.Empty(session.Sandboxes);
    }

    [Fact]
    public async Task Without_json_the_result_is_text_for_a_person()
    {
        session.NewSandbox = () =>
        {
            var sandbox = Sandbox();
            sandbox.GitAnswers["diff --stat --no-color --no-ext-diff --no-textconv " + Head] = new ProcessResult(0, " alt.txt | 2 +-\n", "");
            return sandbox;
        };
        session.Replay(Answer("Fertig."));

        var exit = await session.RunAsync("run", "--task", "Mach es", "--workspace", session.Workspace, "--mode", "auto");

        Assert.Equal(ExitCodes.Ok, exit);
        var text = session.Output.ToString();
        var id = session.SessionIds().Single();
        Assert.StartsWith("Fertig.\n\nStatus: erfolgreich\n1 Anfragen · 0 Tool-Aufrufe · 1'100 Tokens · ", text, StringComparison.Ordinal);
        Assert.EndsWith($"Geänderte Dateien:\n alt.txt | 2 +-\nNeue Dateien:\n neu.txt\nFortsetzen mit: werkbank resume {id}\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_from_the_model_is_cleaned_on_stdout_and_stderr()
    {
        session.Replay(
            ToolCall("toolu_1", "run_command", new { command = "echo \u001b[2J" }),
            Answer("Fertig \u001b]0;Titel\u0007"));

        await session.RunAsync("run", "--task", "Mach es", "--workspace", session.Workspace, "--mode", "auto");

        var all = session.Output.ToString() + session.Error.ToString();
        Assert.DoesNotContain('\u001b', all);
        Assert.Contains("▸ run_command echo ␛[2J", session.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Fertig ␛]0;Titel␇", session.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_json_escapes_control_characters_and_stays_one_object()
    {
        session.Replay(Answer("Fertig \u001b[31m"));

        await Run("--mode", "auto");

        Assert.DoesNotContain('\u001b', session.Output.ToString());
        Assert.Equal("Fertig \u001b[31m", Result().Summary);
    }

    [Fact]
    public async Task The_run_is_stored_and_can_be_resumed()
    {
        session.Replay(Answer("Fertig."));

        await Run("--mode", "auto");

        var (saved, writer) = session.Store.OpenForResume(Result().SessionId!, TimeProvider.System);
        writer.Dispose();
        Assert.Equal(["Mach es", "Fertig."], saved.Messages.Where(message => message.Role != ChatRole.System).Select(Text));
    }

    [Fact]
    public async Task An_ablation_leaves_out_tools_and_prompt_caching_everywhere()
    {
        session.Environment["WERKBANK_DISABLED_TOOLS"] = "edit_file,todo_write";
        session.Environment["WERKBANK_PROMPT_CACHING"] = "false";
        var replay = session.Replay(
            ToolCall("toolu_1", "write_file", new { path = "neu.txt", content = "hallo\n" }),
            Answer("Fertig."));

        Assert.Equal(ExitCodes.Ok, await Run("--mode", "auto"));

        var request = replay.Requests[0];
        Assert.Equal(["read_file", "list_files", "search", "write_file", "run_command"], request.Tools.Select(tool => tool.Name));
        Assert.False(request.PromptCaching);
        Assert.DoesNotContain("edit_file", request.System, StringComparison.Ordinal);
        Assert.DoesNotContain("todo_write", request.System, StringComparison.Ordinal);
        Assert.All(request.Tools, tool => Assert.DoesNotContain("edit_file", tool.Description, StringComparison.Ordinal));
        var header = session.Store.Load(Result().SessionId!).Header;
        Assert.False(header.PromptCaching);
        Assert.Equal(request.Tools.Select(tool => tool.Name), header.Tools.Select(tool => tool.Name));
        Assert.Equal("hallo\n", File.ReadAllText(Path.Join(session.Workspace, "neu.txt")));
    }

    [Fact]
    public async Task Without_an_ablation_all_tools_and_prompt_caching_are_there()
    {
        var replay = session.Replay(Answer("Fertig."));

        Assert.Equal(ExitCodes.Ok, await Run("--mode", "auto"));

        var request = replay.Requests[0];
        Assert.Equal(["read_file", "list_files", "search", "edit_file", "write_file", "run_command", "todo_write"], request.Tools.Select(tool => tool.Name));
        Assert.True(request.PromptCaching);
        Assert.True(session.Store.Load(Result().SessionId!).Header.PromptCaching);
    }

    private Task<int> Run(params string[] options) =>
        session.RunAsync(["run", "--task", "Mach es", "--workspace", session.Workspace, "--json", .. options]);

    private RunResult Result() => RunResult.FromJson(session.Output.ToString());

    private static FakeSandbox Sandbox()
    {
        var sandbox = new FakeSandbox { Untracked = "neu.txt\n" };
        sandbox.GitAnswers["rev-parse --verify -q HEAD"] = new ProcessResult(0, Head + "\n", "");
        sandbox.GitAnswers["diff --no-color --no-ext-diff --no-textconv " + Head] = new ProcessResult(0, TrackedDiff, "");
        sandbox.GitAnswers["diff --no-index --no-color --no-ext-diff --no-textconv -- /dev/null neu.txt"] = new ProcessResult(1, NewFileDiff, "");
        return sandbox;
    }

    /// <summary>Presses Ctrl+C during the first request.</summary>
    private sealed class InterruptingModel(Werkbank.Cli.Terminal.Interrupts interrupts) : IModelClient
    {
        public async Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default)
        {
            interrupts.Interrupt();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("nie erreicht");
        }
    }
}
