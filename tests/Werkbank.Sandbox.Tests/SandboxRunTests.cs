using Werkbank.Core.Processes;
using Werkbank.Tests.Shared;

namespace Werkbank.Sandbox.Tests;

/// <summary>How a command runs: docker exec arguments, timeout, cancellation, workspace limit (fake runner, no Docker).</summary>
public sealed class SandboxRunTests : IDisposable
{
    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-run-");
    private readonly FakeProcessRunner runner = new();

    public SandboxRunTests()
    {
        runner.On("docker", ["exec", "--user", "1000:1000", "werkbank-s", "sh", "-c", "kill -9 -1"], new ProcessResult(0, "", ""));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => workspace.Delete(recursive: true);

    [Fact]
    public async Task Runs_the_command_as_one_argument_under_timeout()
    {
        runner.OnStream("docker", ["exec"], (_, output, _) =>
        {
            output("hello\n");
            output("world\n");
            return Task.FromResult(new StreamResult(3, ""));
        });
        var seen = new List<string>();

        var result = await Sandbox().RunAsync("echo 'a b' && exit 3", TimeSpan.FromSeconds(30), seen.Add, Token);

        Assert.Equal(new CommandResult(CommandStatus.Completed, 3, "hello\nworld\n", result.Duration), result);
        Assert.Equal(["hello\n", "world\n"], seen);
        Assert.Equal(
            ["exec", "--user", "1000:1000", "werkbank-s", "sh", "-c", "exec timeout -s KILL \"$0\" sh -c \"$1\" 2>&1", "30", "echo 'a b' && exit 3"],
            runner.Calls[0].Arguments);
        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task A_kill_after_the_timeout_is_a_timeout_and_stops_everything()
    {
        runner.OnStream("docker", ["exec"], async (_, output, token) =>
        {
            output("started\n");
            await Task.Delay(TimeSpan.FromSeconds(1.2), token);
            return new StreamResult(137, "");
        });

        var result = await Sandbox().RunAsync("sleep 100", TimeSpan.FromSeconds(1), cancellationToken: Token);

        Assert.Equal(CommandStatus.TimedOut, result.Status);
        Assert.Equal("started\n", result.Output);
        Assert.Equal(["exec", "--user", "1000:1000", "werkbank-s", "sh", "-c", "kill -9 -1"], runner.Calls[^1].Arguments);
    }

    [Fact]
    public async Task Exit_code_137_before_the_timeout_is_a_normal_result()
    {
        runner.OnStream("docker", ["exec"], (_, _, _) => Task.FromResult(new StreamResult(137, "")));

        var result = await Sandbox().RunAsync("python big.py", TimeSpan.FromSeconds(30), cancellationToken: Token);

        Assert.Equal(CommandStatus.Completed, result.Status);
        Assert.Equal(137, result.ExitCode);
        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task Cancelling_stops_all_processes_and_throws()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        runner.OnStream("docker", ["exec"], async (_, _, token) =>
        {
            await cancel.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
            return new StreamResult(0, "");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Sandbox().RunAsync("sleep 100", TimeSpan.FromSeconds(30), cancellationToken: cancel.Token));

        Assert.Equal(["exec", "--user", "1000:1000", "werkbank-s", "sh", "-c", "kill -9 -1"], runner.Calls[^1].Arguments);
    }

    [Fact]
    public async Task A_workspace_over_the_limit_while_running_stops_the_command()
    {
        runner.OnStream("docker", ["exec"], async (_, _, token) =>
        {
            await File.WriteAllBytesAsync(Path.Join(workspace.FullName, "big.bin"), new byte[4096], token);
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return new StreamResult(0, "");
        });
        var options = new SandboxOptions { Image = SandboxImages.Python, WorkspaceLimit = 1024, WorkspaceCheckInterval = TimeSpan.FromMilliseconds(100) };

        var result = await Sandbox(options).RunAsync("dd if=/dev/zero of=big.bin", TimeSpan.FromSeconds(60), cancellationToken: Token);

        Assert.Equal(CommandStatus.WorkspaceTooLarge, result.Status);
        Assert.Equal(4096, result.WorkspaceBytes);
        Assert.True(result.Duration < TimeSpan.FromSeconds(10), $"{result.Duration}");
        Assert.Equal(["exec", "--user", "1000:1000", "werkbank-s", "sh", "-c", "kill -9 -1"], runner.Calls[^1].Arguments);
    }

    [Fact]
    public async Task A_workspace_over_the_limit_after_the_command_is_reported()
    {
        runner.OnStream("docker", ["exec"], async (_, _, token) =>
        {
            await File.WriteAllBytesAsync(Path.Join(workspace.FullName, "big.bin"), new byte[4096], token);
            return new StreamResult(0, "");
        });
        var options = new SandboxOptions { Image = SandboxImages.Python, WorkspaceLimit = 1024, WorkspaceCheckInterval = TimeSpan.FromHours(1) };

        var result = await Sandbox(options).RunAsync("dd", TimeSpan.FromSeconds(60), cancellationToken: Token);

        Assert.Equal(CommandStatus.WorkspaceTooLarge, result.Status);
    }

    [Fact]
    public async Task Errors_of_docker_itself_are_sandbox_exceptions()
    {
        runner.OnStream("docker", ["exec"], (_, _, _) =>
            Task.FromResult(new StreamResult(1, "Error response from daemon: container werkbank-s is not running\n")));

        var exception = await Assert.ThrowsAsync<SandboxException>(() => Sandbox().RunAsync("ls", TimeSpan.FromSeconds(5), cancellationToken: Token));

        Assert.Equal("Error response from daemon: container werkbank-s is not running", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(601)]
    public async Task Timeouts_outside_the_range_are_refused(int seconds)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Sandbox().RunAsync("ls", TimeSpan.FromSeconds(seconds), cancellationToken: Token));
    }

    [Fact]
    public async Task Git_runs_fixed_commands_without_a_shell_and_dispose_removes_the_container()
    {
        runner.On("docker", ["exec", "--user", "1000:1000", "werkbank-s", "git"], new ProcessResult(0, " 1 file changed\n", ""));
        runner.On("docker", ["rm"], new ProcessResult(0, "", ""));
        var sandbox = Sandbox();

        var git = await sandbox.GitAsync(["diff", "--stat"], Token);
        await sandbox.DisposeAsync();
        await sandbox.DisposeAsync();

        Assert.Equal(" 1 file changed\n", git.Stdout);
        Assert.Equal(["exec", "--user", "1000:1000", "werkbank-s", "git", "diff", "--stat"], runner.Calls[0].Arguments);
        Assert.Equal(["rm", "--force", "werkbank-s"], runner.Calls[^1].Arguments);
        Assert.Equal(1, runner.Calls.Count(call => call.Arguments[0] == "rm"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => sandbox.RunAsync("ls", TimeSpan.FromSeconds(5), cancellationToken: Token));
    }

    private Sandbox Sandbox(SandboxOptions? options = null) =>
        new(runner, "werkbank-s", workspace.FullName, options ?? new SandboxOptions { Image = SandboxImages.Python }, new SandboxUser(1000, 1000));
}
