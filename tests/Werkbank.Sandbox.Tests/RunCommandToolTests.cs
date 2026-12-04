using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Processes;

namespace Werkbank.Sandbox.Tests;

public sealed class RunCommandToolTests
{
    private const string Model = "claude-sonnet-5-5";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_finished_command_reports_exit_code_and_output()
    {
        var sandbox = new FakeSandbox(new CommandResult(CommandStatus.Completed, 1, "FAILED test_x\n", TimeSpan.FromSeconds(2)));

        var result = await Run(sandbox, new { command = "pytest -q" });

        Assert.Equal(new ToolOutcome("Exit code: 1\nFAILED test_x"), result);
        Assert.Equal(("pytest -q", TimeSpan.FromSeconds(120)), sandbox.Calls.Single());
    }

    [Fact]
    public async Task No_output_says_so_and_timeout_s_is_used()
    {
        var sandbox = new FakeSandbox(new CommandResult(CommandStatus.Completed, 0, "", TimeSpan.Zero));

        var result = await Run(sandbox, new { command = "true", timeout_s = 600 });

        Assert.Equal("Exit code: 0\n(no output)", result.Content);
        Assert.Equal(TimeSpan.FromSeconds(600), sandbox.Calls.Single().Timeout);
    }

    [Fact]
    public async Task Exit_code_137_hints_at_the_memory_limit()
    {
        var result = await Run(new FakeSandbox(new CommandResult(CommandStatus.Completed, 137, "", TimeSpan.Zero)), new { command = "python big.py" });

        Assert.False(result.IsError);
        Assert.Equal("Exit code: 137 (killed, for example by the memory limit of 2 GB)\n(no output)", result.Content);
    }

    [Fact]
    public async Task A_timeout_is_an_error_with_the_output_so_far()
    {
        var result = await Run(new FakeSandbox(new CommandResult(CommandStatus.TimedOut, 137, "waiting...\n", TimeSpan.FromSeconds(5))), new { command = "npm start", timeout_s = 5 });

        Assert.Equal(ToolOutcome.Error("Timed out after 5 s; all processes of the command were stopped. Output so far:\nwaiting..."), result);
    }

    [Fact]
    public async Task A_too_large_workspace_is_an_error()
    {
        var sandbox = new FakeSandbox(new CommandResult(CommandStatus.WorkspaceTooLarge, -1, "", TimeSpan.Zero, 2_684_354_560));

        var result = await Run(sandbox, new { command = "dd if=/dev/zero of=x" });

        Assert.Equal(
            ToolOutcome.Error("Stopped: the workspace grew beyond the limit of 2 GB (2.5 GB now). All processes of the command were stopped; delete files that are not needed."),
            result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(601)]
    public async Task Timeouts_outside_the_range_are_refused(int seconds)
    {
        var sandbox = new FakeSandbox(new CommandResult(CommandStatus.Completed, 0, "", TimeSpan.Zero));

        var result = await Run(sandbox, new { command = "ls", timeout_s = seconds });

        Assert.Equal(ToolOutcome.Error("timeout_s must be between 1 and 600."), result);
        Assert.Empty(sandbox.Calls);
    }

    [Fact]
    public async Task A_broken_sandbox_is_an_error()
    {
        var result = await Run(new FakeSandbox(new SandboxException("container werkbank-x is not running")), new { command = "ls" });

        Assert.Equal(ToolOutcome.Error("The sandbox failed: container werkbank-x is not running"), result);
    }

    [Fact]
    public async Task The_observer_sees_the_output_live()
    {
        var observer = new RecordingObserver();
        var sandbox = new FakeSandbox(new CommandResult(CommandStatus.Completed, 0, "a\nb\n", TimeSpan.Zero), ["a\n", "b\n"]);

        await new RunCommandTool(sandbox, observer).ExecuteAsync(JsonSerializer.SerializeToElement(new { command = "ls" }), Token);

        Assert.Equal(["a\n", "b\n"], observer.Chunks);
    }

    [Fact]
    public async Task Runs_in_the_agent_loop_with_replay()
    {
        var sandbox = new FakeSandbox(new CommandResult(CommandStatus.Completed, 0, "1 passed\n", TimeSpan.Zero));
        var replay = new ReplayModelClient(new ReplayScript([
            Response(StopReason.ToolUse, new ToolUseBlock("toolu_1", "run_command", JsonDocument.Parse("""{"command":"pytest -q"}""").RootElement.Clone())),
            Response(StopReason.ToolUse, new ToolUseBlock("toolu_2", "run_command", JsonDocument.Parse("""{"command":"ls","timeout_s":"5"}""").RootElement.Clone())),
            Response(StopReason.EndTurn, new TextBlock("Tests grün.")),
        ]));
        var loop = new AgentLoop(
            replay,
            new ToolDispatcher([new RunCommandTool(sandbox)], AllowAllGate.Instance),
            new AgentOptions { Model = Model, SystemPrompt = "System-Prompt" },
            ModelPricing.Default);

        var run = await loop.RunAsync("Lass die Tests laufen", cancellationToken: Token);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.Equal(new ToolResultBlock("toolu_1", "Exit code: 0\n1 passed"), Assert.Single(replay.Requests[1].Messages[^1].Content));
        var invalid = Assert.IsType<ToolResultBlock>(Assert.Single(replay.Requests[2].Messages[^1].Content));
        Assert.True(invalid.IsError);
        Assert.StartsWith("Invalid input for run_command:", invalid.Content, StringComparison.Ordinal);
        Assert.StartsWith("Runs a shell command (sh -c) in the sandbox container", replay.Requests[0].Tools.Single().Description, StringComparison.Ordinal);
    }

    private static Task<ToolOutcome> Run(ISandbox sandbox, object input) =>
        new RunCommandTool(sandbox).ExecuteAsync(JsonSerializer.SerializeToElement(input), Token);

    private static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(100, 10, 0, 0))],
    };

    private sealed class FakeSandbox : ISandbox
    {
        private readonly CommandResult? result;
        private readonly SandboxException? failure;
        private readonly string[] chunks;

        public FakeSandbox(CommandResult result, string[]? chunks = null)
        {
            this.result = result;
            this.chunks = chunks ?? [];
        }

        public FakeSandbox(SandboxException failure)
        {
            this.failure = failure;
            chunks = [];
        }

        public SandboxOptions Options { get; } = new() { Image = SandboxImages.Python };

        public List<(string Command, TimeSpan Timeout)> Calls { get; } = [];

        public Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CommandResult> RunAsync(string command, TimeSpan timeout, Action<string>? onOutput = null, CancellationToken cancellationToken = default)
        {
            Calls.Add((command, timeout));
            foreach (var chunk in chunks)
            {
                onOutput?.Invoke(chunk);
            }

            return failure is null ? Task.FromResult(result!) : Task.FromException<CommandResult>(failure);
        }
    }

    private sealed class RecordingObserver : ICommandOutputObserver
    {
        public List<string> Chunks { get; } = [];

        public void CommandOutput(string chunk) => Chunks.Add(chunk);
    }
}
