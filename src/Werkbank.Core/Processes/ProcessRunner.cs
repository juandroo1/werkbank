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

/// <summary>Optional settings of a process start.</summary>
/// <param name="StandardInput">Text written to stdin, then stdin is closed; null closes it at once.</param>
/// <param name="Environment">The complete environment of the process (replaces the inherited one); null inherits it.</param>
/// <param name="WorkingDirectory">Working directory; null keeps the current one.</param>
public sealed record ProcessOptions(
    string? StandardInput = null,
    IReadOnlyDictionary<string, string>? Environment = null,
    string? WorkingDirectory = null);

/// <summary>Runs a host program to completion; tests replace it with a fake.</summary>
public interface IProcessRunner
{
    /// <param name="executable">One of the two allowed host programs.</param>
    /// <param name="arguments">Passed one by one, without a shell and without quoting.</param>
    /// <param name="timeout">After this time the process tree is killed and <see cref="TimeoutException"/> is thrown.</param>
    /// <param name="options">Stdin, environment and working directory.</param>
    /// <param name="cancellationToken">Kills the process tree when cancelled.</param>
    /// <exception cref="HostExecutableNotFoundException">The program cannot be started.</exception>
    Task<ProcessResult> RunAsync(
        HostExecutable executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        ProcessOptions? options = null,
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
        ProcessOptions? options = null,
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
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        if (options?.WorkingDirectory is { } workingDirectory)
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        if (options?.Environment is { } environment)
        {
            startInfo.Environment.Clear();
            foreach (var (name, value) in environment)
            {
                startInfo.Environment[name] = value;
            }
        }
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

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            if (options?.StandardInput is { } input)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), timeoutSource.Token);
            }

            process.StandardInput.Close();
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
