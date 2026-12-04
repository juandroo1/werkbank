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

/// <summary>Exit code of a process whose output was streamed, and the start of its stderr.</summary>
/// <param name="Stderr">At most the first <see cref="ProcessRunner.MaxStreamedStderr"/> characters.</param>
public sealed record StreamResult(int ExitCode, string Stderr);

/// <summary>
/// A process on this host, identified by PID and start time, so a reused PID does not count as the same process. Used
/// for the owner label of sandbox containers (plan.md, section 6).
/// </summary>
/// <param name="StartedUnixMs">Start time in milliseconds since 1970 (UTC).</param>
public sealed record ProcessIdentity(int ProcessId, long StartedUnixMs)
{
    /// <summary>Start times read twice can differ slightly on Linux (computed from the boot time).</summary>
    private const long Tolerance = 2_000;

    public static ProcessIdentity Current()
    {
        using var process = Process.GetCurrentProcess();
        return new ProcessIdentity(process.Id, StartOf(process));
    }

    /// <summary>Whether this process still runs; false if the PID is gone or belongs to a newer process.</summary>
    public bool IsAlive()
    {
        try
        {
            using var process = Process.GetProcessById(ProcessId);
            return Math.Abs(StartOf(process) - StartedUnixMs) <= Tolerance;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    private static long StartOf(Process process) => new DateTimeOffset(process.StartTime.ToUniversalTime()).ToUnixTimeMilliseconds();
}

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

    /// <summary>
    /// Runs a host program and hands its stdout to <paramref name="onOutput"/> while it runs, block by block, without
    /// collecting it: the caller limits what it keeps (run_command, spec AK-3.2). Stdin is closed at once.
    /// </summary>
    /// <param name="executable">One of the two allowed host programs.</param>
    /// <param name="arguments">Passed one by one, without a shell and without quoting.</param>
    /// <param name="onOutput">Receives stdout as it arrives; called on one thread at a time.</param>
    /// <param name="cancellationToken">Kills the process tree when cancelled; then <see cref="OperationCanceledException"/> follows.</param>
    /// <exception cref="HostExecutableNotFoundException">The program cannot be started.</exception>
    Task<StreamResult> StreamAsync(
        HostExecutable executable,
        IReadOnlyList<string> arguments,
        Action<string> onOutput,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The only place in Werkbank that starts processes on the host (architecture test <c>HostProcessTests</c>).
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    public const int MaxStreamedStderr = 10_000;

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

    public async Task<StreamResult> StreamAsync(
        HostExecutable executable,
        IReadOnlyList<string> arguments,
        Action<string> onOutput,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(onOutput);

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
        var stdout = Pump(process.StandardOutput, onOutput);
        var stderr = new StringBuilder();
        var stderrPump = Pump(process.StandardError, chunk =>
        {
            if (stderr.Length < MaxStreamedStderr)
            {
                stderr.Append(chunk.AsSpan(0, Math.Min(chunk.Length, MaxStreamedStderr - stderr.Length)));
            }
        });

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(stdout, stderrPump);
            throw;
        }

        await Task.WhenAll(stdout, stderrPump);
        return new StreamResult(process.ExitCode, stderr.ToString());
    }

    /// <summary>Reads a stream to its end and hands on every block; the decoder keeps multi-byte characters whole.</summary>
    private static async Task Pump(StreamReader reader, Action<string> onOutput)
    {
        var buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None)) > 0)
        {
            onOutput(new string(buffer, 0, read));
        }
    }
}
