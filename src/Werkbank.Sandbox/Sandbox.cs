using System.Diagnostics.CodeAnalysis;

using Werkbank.Core.Processes;

namespace Werkbank.Sandbox;

public enum CommandStatus
{
    /// <summary>The command ended by itself, with any exit code.</summary>
    Completed,

    /// <summary>The timeout was reached; all processes of the command were stopped.</summary>
    TimedOut,

    /// <summary>The workspace grew beyond the limit; all processes of the command were stopped.</summary>
    WorkspaceTooLarge,
}

/// <param name="Output">stdout and stderr together, cut in the middle when long.</param>
/// <param name="WorkspaceBytes">Size of the workspace when it was too large; otherwise null.</param>
public sealed record CommandResult(CommandStatus Status, int ExitCode, string Output, TimeSpan Duration, long? WorkspaceBytes = null);

/// <summary>Runs commands in the sandbox; <c>run_command</c> depends on this, tests replace it.</summary>
public interface ISandbox
{
    SandboxOptions Options { get; }

    /// <param name="onOutput">Receives the output as it arrives, for the terminal UI.</param>
    /// <exception cref="SandboxException">Docker failed, for example because the container is gone.</exception>
    /// <exception cref="OperationCanceledException">Cancelled; all processes of the command were stopped.</exception>
    Task<CommandResult> RunAsync(string command, TimeSpan timeout, Action<string>? onOutput = null, CancellationToken cancellationToken = default);

    /// <summary>Git with fixed arguments in the sandbox, never on the host (spec AK-1.4, plan.md, section 6).</summary>
    Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default);
}

/// <summary>
/// The container of one session (spec AK-3.1, AK-3.2). Commands run per <c>docker exec</c> as the sandbox user inside
/// <c>timeout -s KILL</c>, which stops the whole process group; after a timeout, a cancellation or a too large
/// workspace, <c>kill -9 -1</c> as that user also stops processes that left the group. The container itself runs as
/// <c>nobody</c> with an init process, so this never hits init or the keeper (plan.md, section 11).
/// </summary>
public sealed class Sandbox : ISandbox, IAsyncDisposable
{
    /// <summary>
    /// Runs the command (<c>$1</c>) under <c>timeout</c> with <c>$0</c> seconds, stdout and stderr together. The command
    /// is its own argument: nothing is quoted, nothing can break out.
    /// </summary>
    internal const string Wrapper = "exec timeout -s KILL \"$0\" sh -c \"$1\" 2>&1";

    private static readonly TimeSpan DockerTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HostGrace = TimeSpan.FromSeconds(10);

    private readonly IProcessRunner runner;
    private readonly SandboxUser user;
    private bool disposed;

    internal Sandbox(IProcessRunner runner, string container, string workspace, SandboxOptions options, SandboxUser user)
    {
        this.runner = runner;
        this.user = user;
        Container = container;
        Workspace = workspace;
        Options = options;
    }

    public string Container { get; }

    /// <summary>Full path of the workspace on the host.</summary>
    public string Workspace { get; }

    public SandboxOptions Options { get; }

    public async Task<CommandResult> RunAsync(string command, TimeSpan timeout, Action<string>? onOutput = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ObjectDisposedException.ThrowIf(disposed, this);
        if (timeout <= TimeSpan.Zero || timeout > SandboxOptions.MaxTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Timeout zwischen 1 s und 600 s.");
        }

        var seconds = (int)Math.Ceiling(timeout.TotalSeconds);
        var output = new OutputBuffer();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(timeout + HostGrace);
        long? tooLarge = null;
        using var monitorStop = new CancellationTokenSource();
        var monitor = MonitorWorkspaceAsync(size => { tooLarge = size; stop.Cancel(); }, monitorStop.Token);

        var started = TimeProvider.System.GetTimestamp();
        StreamResult? result = null;
        try
        {
            result = await runner.StreamAsync(
                HostExecutable.Docker,
                ["exec", "--user", user.ToString(), Container, "sh", "-c", Wrapper, seconds.ToString(System.Globalization.CultureInfo.InvariantCulture), command],
                chunk =>
                {
                    output.Append(chunk);
                    onOutput?.Invoke(chunk);
                },
                stop.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await StopAllAsync();
            throw;
        }
        catch (OperationCanceledException)
        {
            // Host deadline or workspace limit: handled below.
        }
        finally
        {
            await monitorStop.CancelAsync();
            await monitor;
        }

        var duration = TimeProvider.System.GetElapsedTime(started);
        tooLarge ??= Oversized();
        if (tooLarge is { } size)
        {
            await StopAllAsync();
            return new CommandResult(CommandStatus.WorkspaceTooLarge, result?.ExitCode ?? -1, output.ToString(), duration, size);
        }

        if (result is null || (result.ExitCode == 137 && duration >= timeout))
        {
            await StopAllAsync();
            return new CommandResult(CommandStatus.TimedOut, result?.ExitCode ?? -1, output.ToString(), duration);
        }

        if (result.Stderr.Length > 0)
        {
            // The command's stderr goes into the output; what comes here is from docker or the wrapper.
            throw new SandboxException(SandboxManager.FirstLine(result.Stderr) ?? "docker exec failed.");
        }

        return new CommandResult(CommandStatus.Completed, result.ExitCode, output.ToString(), duration);
    }

    /// <summary>A fixed Git command in the sandbox, without a shell (plan.md, section 6); a repository's Git configuration only acts there.</summary>
    public Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ObjectDisposedException.ThrowIf(disposed, this);
        return runner.RunAsync(HostExecutable.Docker, ["exec", "--user", user.ToString(), Container, "git", .. arguments], DockerTimeout, cancellationToken: cancellationToken);
    }

    /// <summary>Removes the container (spec AK-3.4).</summary>
    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        await runner.RunAsync(HostExecutable.Docker, ["rm", "--force", Container], DockerTimeout);
    }

    /// <summary>Stops every process of the sandbox user: the command, its background processes and those that left its group.</summary>
    [SuppressMessage("Design", "CA1031", Justification = "Best effort; the result reports the stop either way.")]
    private async Task StopAllAsync()
    {
        try
        {
            await runner.RunAsync(HostExecutable.Docker, ["exec", "--user", user.ToString(), Container, "sh", "-c", "kill -9 -1"], DockerTimeout);
        }
        catch (Exception)
        {
            // The container may be gone; then nothing runs anymore.
        }
    }

    private long? Oversized()
    {
        var size = WorkspaceSize.Measure(Workspace);
        return size > Options.WorkspaceLimit ? size : null;
    }

    private async Task MonitorWorkspaceAsync(Action<long> exceeded, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(Options.WorkspaceCheckInterval, cancellationToken);
                if (await Task.Run(Oversized, cancellationToken) is { } size)
                {
                    exceeded(size);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The command ended.
        }
    }
}
