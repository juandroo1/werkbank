using Werkbank.Core.Processes;

namespace Werkbank.Tests.Shared;

/// <summary>
/// Answers process starts from a table instead of starting anything. A handler is chosen by program name and the
/// leading arguments; calls without a handler fail the test.
/// </summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly List<(string Program, string[] Prefix, Func<ProcessResult> Handler)> handlers = [];

    public List<(string Program, string FileName, IReadOnlyList<string> Arguments)> Calls { get; } = [];

    public FakeProcessRunner On(string program, string[] argumentPrefix, ProcessResult result) =>
        On(program, argumentPrefix, () => result);

    public FakeProcessRunner On(string program, string[] argumentPrefix, Func<ProcessResult> handler)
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
        CancellationToken cancellationToken = default)
    {
        Calls.Add((executable.Name, executable.FileName, arguments));
        var match = handlers.LastOrDefault(handler =>
            handler.Program == executable.Name && arguments.Take(handler.Prefix.Length).SequenceEqual(handler.Prefix));

        if (match.Handler is null)
        {
            throw new InvalidOperationException($"Unerwarteter Prozessstart: {executable.Name} {string.Join(' ', arguments)}");
        }

        return Task.FromResult(match.Handler());
    }

    public static Func<ProcessResult> NotFound(string program) =>
        () => throw new HostExecutableNotFoundException(
            program == "docker" ? HostExecutable.Docker : HostExecutable.Claude(program),
            new System.ComponentModel.Win32Exception(2));
}
