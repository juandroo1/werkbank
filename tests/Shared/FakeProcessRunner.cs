using Werkbank.Core.Processes;

namespace Werkbank.Tests.Shared;

/// <summary>
/// Answers process starts from a table instead of starting anything. A handler is chosen by program name and the
/// leading arguments; calls without a handler fail the test.
/// </summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly List<(string Program, string[] Prefix, Func<FakeProcessCall, CancellationToken, Task<ProcessResult>> Handler)> handlers = [];

    public List<FakeProcessCall> Calls { get; } = [];

    public FakeProcessRunner On(string program, string[] argumentPrefix, ProcessResult result) =>
        On(program, argumentPrefix, () => result);

    public FakeProcessRunner On(string program, string[] argumentPrefix, Func<ProcessResult> handler) =>
        On(program, argumentPrefix, (_, _) => Task.FromResult(handler()));

    /// <summary>Handler that sees the call while it runs, e.g. to read files that are deleted afterwards.</summary>
    public FakeProcessRunner On(string program, string[] argumentPrefix, Func<FakeProcessCall, CancellationToken, Task<ProcessResult>> handler)
    {
        handlers.Add((program, argumentPrefix, handler));
        return this;
    }

    /// <summary>A healthy Docker Desktop with all sandbox images.</summary>
    public FakeProcessRunner WithHealthyDocker() =>
        On("docker", ["info"], new ProcessResult(0, "29.9.3|linux|x86_64|Docker Desktop\n", ""))
            .On("docker", ["image", "inspect"], new ProcessResult(0, "sha256:abc\n", ""));

    public Task<ProcessResult> RunAsync(
        HostExecutable executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        ProcessOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var call = new FakeProcessCall(executable.Name, executable.FileName, arguments, timeout, options ?? new ProcessOptions());
        Calls.Add(call);
        var match = handlers.LastOrDefault(handler =>
            handler.Program == executable.Name && arguments.Take(handler.Prefix.Length).SequenceEqual(handler.Prefix));

        if (match.Handler is null)
        {
            throw new InvalidOperationException($"Unerwarteter Prozessstart: {executable.Name} {string.Join(' ', arguments)}");
        }

        return match.Handler(call, cancellationToken);
    }

    public static Func<ProcessResult> NotFound(string program) =>
        () => throw new HostExecutableNotFoundException(
            program == "docker" ? HostExecutable.Docker : HostExecutable.Claude(program),
            new System.ComponentModel.Win32Exception(2));
}

/// <summary>A process start the fake received.</summary>
public sealed record FakeProcessCall(string Program, string FileName, IReadOnlyList<string> Arguments, TimeSpan Timeout, ProcessOptions Options);
