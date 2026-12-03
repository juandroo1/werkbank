using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Werkbank.Core.Processes;

/// <summary>Exit code and output of a finished process.</summary>
public sealed record ProcessResult(int ExitCode, string Stdout, string Stderr)
{
    public bool Succeeded => ExitCode == 0;
}

/// <summary>The executable could not be started (not installed, not on the PATH, no permission).</summary>
public sealed class HostExecutableNotFoundException(HostExecutable executable, Exception inner)
    : Exception($"'{executable.FileName}' wurde nicht gefunden oder kann nicht gestartet werden.", inner)
{
    public HostExecutable Executable { get; } = executable;
}

/// <summary>Runs a host program to completion; tests replace it with a fake.</summary>
public interface IProcessRunner
{
    /// <param name="executable">One of the two allowed host programs.</param>
    /// <param name="arguments">Passed one by one, without a shell and without quoting.</param>
    /// <param name="timeout">After this time the process tree is killed and <see cref="TimeoutException"/> is thrown.</param>
    /// <param name="cancellationToken">Kills the process tree when cancelled.</param>
    /// <exception cref="HostExecutableNotFoundException">The program cannot be started.</exception>
    Task<ProcessResult> RunAsync(
        HostExecutable executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The only place in Werkbank that starts processes on the host (architecture test <c>HostProcessTests</c>).
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(
        HostExecutable executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo(executable.FileName)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new HostExecutableNotFoundException(executable, exception);
        }

        process.StandardInput.Close();

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"'{executable.Name}' hat nach {timeout.TotalSeconds:0} s nicht geantwortet.");
        }

        return new ProcessResult(process.ExitCode, await stdout, await stderr);
    }
}
