using System.Globalization;

using Werkbank.Core.Processes;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// The sandbox of a session against the real Docker (spec AK-3.1 to AK-3.4, threat model in plan.md, section 6).
/// Every test gets its own workspace copy and container. Needs Docker and the built images.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SandboxDockerTests : IAsyncDisposable
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(30);

    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-sandbox-");
    private readonly ProcessRunner runner = new();
    private readonly List<Sandbox> sandboxes = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var sandbox in sandboxes)
        {
            await sandbox.DisposeAsync();
        }

        workspace.Delete(recursive: true);
    }

    [Fact]
    public async Task The_container_has_every_restriction()
    {
        var sandbox = await StartAsync();

        var inspect = await Docker("inspect", "--format",
            "{{.HostConfig.NetworkMode}}|{{.HostConfig.ReadonlyRootfs}}|{{.HostConfig.CapDrop}}|{{.HostConfig.PidsLimit}}|{{.HostConfig.Memory}}|{{.HostConfig.NanoCpus}}|{{.HostConfig.SecurityOpt}}|{{.HostConfig.Init}}|{{.Config.User}}|{{len .Mounts}}",
            sandbox.Container);

        Assert.Equal("none|true|[ALL]|256|2147483648|2000000000|[no-new-privileges]|true|65534:65534|1", inspect.Stdout.Trim());
    }

    [Fact]
    public async Task Inside_there_is_no_network_no_root_no_host_variables_and_nothing_executable_outside_the_workspace()
    {
        Environment.SetEnvironmentVariable("WERKBANK_TEST_SECRET", "geheim");
        var sandbox = await StartAsync();

        var result = await sandbox.RunAsync(
            "ls /sys/class/net; id -u; env | grep -c geheim; "
            + "touch /etc/x 2>/dev/null || echo root-read-only; "
            + "printf '#!/bin/sh\\necho ran' > /tmp/s.sh && chmod +x /tmp/s.sh && (/tmp/s.sh 2>/dev/null || echo tmp-noexec); "
            + "touch ~/h && echo home-writable",
            Short,
            cancellationToken: Token);

        var uid = SandboxUser.ForHost().Uid.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(["lo", uid, "0", "root-read-only", "tmp-noexec", "home-writable"], Lines(result.Output));
        Assert.NotEqual("0", uid);
    }

    [Fact]
    public async Task Network_only_when_allowed()
    {
        var sandbox = await StartAsync(new SandboxOptions { Image = SandboxImages.Python, AllowNetwork = true });

        var inspect = await Docker("inspect", "--format", "{{.HostConfig.NetworkMode}}", sandbox.Container);

        Assert.Equal("bridge", inspect.Stdout.Trim());
    }

    [Fact]
    public async Task Output_comes_in_order_with_the_exit_code()
    {
        var sandbox = await StartAsync();
        var live = new List<string>();

        var result = await sandbox.RunAsync("echo out; echo err >&2; echo 'quoted \"$HOME\" stays'; exit 7", Short, live.Add, Token);

        Assert.Equal(new CommandResult(CommandStatus.Completed, 7, "out\nerr\nquoted \"$HOME\" stays\n", result.Duration), result);
        Assert.Equal(result.Output, string.Concat(live));
    }

    [Fact]
    public async Task A_timeout_stops_background_processes_and_those_that_left_the_group()
    {
        var sandbox = await StartAsync();

        var result = await sandbox.RunAsync("sleep 101 & setsid sleep 102 & echo started; wait", TimeSpan.FromSeconds(2), cancellationToken: Token);
        var processes = await Processes(sandbox);

        Assert.Equal(CommandStatus.TimedOut, result.Status);
        Assert.Equal("started\n", result.Output);
        Assert.DoesNotContain("sleep 101", processes, StringComparison.Ordinal);
        Assert.DoesNotContain("sleep 102", processes, StringComparison.Ordinal);
        Assert.Contains("sleep infinity", processes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelling_stops_the_command_in_the_container()
    {
        var sandbox = await StartAsync();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancel.CancelAfter(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sandbox.RunAsync("sleep 103", Short, cancellationToken: cancel.Token));

        Assert.DoesNotContain("sleep 103", await Processes(sandbox), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_flood_of_output_is_cut_while_reading()
    {
        var sandbox = await StartAsync();

        var result = await sandbox.RunAsync("head -c 50000000 /dev/zero | tr '\\0' 'x'; echo; echo end", TimeSpan.FromSeconds(120), cancellationToken: Token);

        Assert.Equal(0, result.ExitCode);
        Assert.True(result.Output.Length < 30_100, $"{result.Output.Length}");
        Assert.Contains("characters cut ...]", result.Output, StringComparison.Ordinal);
        Assert.EndsWith("x\nend\n", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fork_bomb_hits_the_process_limit()
    {
        var sandbox = await StartAsync();

        var result = await sandbox.RunAsync("i=0; while [ $i -lt 400 ]; do sleep 60 & i=$((i+1)); done; echo spawned", TimeSpan.FromSeconds(10), cancellationToken: Token);

        Assert.Contains("fork", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sleep 60", await Processes(sandbox), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_workspace_over_the_limit_stops_the_command()
    {
        var sandbox = await StartAsync(new SandboxOptions
        {
            Image = SandboxImages.Python,
            WorkspaceLimit = 5 * 1024 * 1024,
            WorkspaceCheckInterval = TimeSpan.FromMilliseconds(500),
        });

        var result = await sandbox.RunAsync("head -c 20000000 /dev/zero > big.bin; sleep 104", TimeSpan.FromSeconds(60), cancellationToken: Token);

        Assert.Equal(CommandStatus.WorkspaceTooLarge, result.Status);
        Assert.True(result.Duration < TimeSpan.FromSeconds(30), $"{result.Duration}");
        Assert.DoesNotContain("sleep 104", await Processes(sandbox), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Join(workspace.FullName, "big.bin")));
    }

    [Fact]
    public async Task Git_works_in_the_mounted_workspace()
    {
        var sandbox = await StartAsync();

        var shell = await sandbox.RunAsync("git init -q && echo x > a.txt && git status --short", Short, cancellationToken: Token);
        var fixedCommand = await sandbox.GitAsync(["status", "--porcelain"], Token);

        Assert.Equal("?? a.txt\n", shell.Output);
        Assert.True(fixedCommand.Succeeded, fixedCommand.Stderr);
        Assert.Equal("?? a.txt\n", fixedCommand.Stdout);
    }

    [Fact]
    public async Task Files_created_in_the_sandbox_stay_usable_on_the_host()
    {
        var sandbox = await StartAsync();

        await sandbox.RunAsync("mkdir -p sub/deep && echo x > sub/deep/f.txt", Short, cancellationToken: Token);

        File.WriteAllText(Path.Join(workspace.FullName, "sub", "deep", "host.txt"), "host");
        File.Delete(Path.Join(workspace.FullName, "sub", "deep", "f.txt"));
        Directory.Delete(Path.Join(workspace.FullName, "sub"), recursive: true);
    }

    [Fact]
    public async Task Dispose_removes_the_container()
    {
        var sandbox = await StartAsync();

        await sandbox.DisposeAsync();

        Assert.False((await Docker("inspect", sandbox.Container)).Succeeded);
    }

    [Fact]
    public async Task Cleanup_removes_containers_of_dead_owners_and_keeps_running_sessions()
    {
        var live = await StartAsync();
        var orphan = $"werkbank-test-orphan-{Guid.NewGuid():N}"[..36];
        var started = await Docker(
            "run", "--detach", "--name", orphan, "--network", "none",
            "--label", $"{SandboxManager.OwnerLabel}={Environment.MachineName}:2147483646:1",
            SandboxImages.Python, "sleep", "infinity");
        Assert.True(started.Succeeded, started.Stderr);

        try
        {
            var removed = await new SandboxManager(runner).CleanupOrphansAsync(Token);

            Assert.NotEmpty(removed);
            Assert.False((await Docker("inspect", orphan)).Succeeded);
            Assert.True((await Docker("inspect", live.Container)).Succeeded);
        }
        finally
        {
            await Docker("rm", "--force", orphan);
        }
    }

    private async Task<Sandbox> StartAsync(SandboxOptions? options = null)
    {
        var sandbox = await new SandboxManager(runner).StartAsync(
            $"test-{Guid.NewGuid():N}"[..20], workspace.FullName, options ?? new SandboxOptions { Image = SandboxImages.Python }, Token);
        sandboxes.Add(sandbox);
        return sandbox;
    }

    /// <summary>Command lines of all processes in the container, read from /proc.</summary>
    private static async Task<string> Processes(Sandbox sandbox)
    {
        var result = await sandbox.RunAsync("for p in /proc/[0-9]*; do tr '\\0' ' ' < $p/cmdline 2>/dev/null; echo; done", Short, cancellationToken: Token);
        return result.Output;
    }

    private Task<ProcessResult> Docker(params string[] arguments) => runner.RunAsync(HostExecutable.Docker, arguments, Short, cancellationToken: Token);

    private static string[] Lines(string output) => output.Trim().Split('\n');
}
