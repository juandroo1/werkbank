using Werkbank.Core.Llm.ClaudeCode;
using Werkbank.Core.Processes;

namespace Werkbank.Core.Tests.Processes;

public class ProcessRunnerTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Claude_requires_a_path(string path)
    {
        Assert.Throws<ArgumentException>(() => HostExecutable.Claude(path));
    }

    [Fact]
    public void Only_docker_and_claude_exist()
    {
        Assert.Equal("docker", HostExecutable.Docker.Name);
        Assert.Equal("docker", HostExecutable.Docker.FileName);
        Assert.Equal("claude", HostExecutable.Claude(" /usr/local/bin/claude ").Name);
        Assert.Equal("/usr/local/bin/claude", HostExecutable.Claude(" /usr/local/bin/claude ").FileName);
        Assert.Empty(typeof(HostExecutable).GetConstructors());
    }

    [Fact]
    public async Task A_missing_program_raises_not_found()
    {
        var missing = HostExecutable.Claude("werkbank-missing-program-" + Guid.NewGuid().ToString("N"));

        var exception = await Assert.ThrowsAsync<HostExecutableNotFoundException>(
            () => new ProcessRunner().RunAsync(missing, ["--version"], TimeSpan.FromSeconds(10), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(missing, exception.Executable);
        Assert.Contains("wurde nicht gefunden", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Claude_version_failure_includes_stderr()
    {
        var runner = new StubRunner(new ProcessResult(1, "", "not logged in\n"));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ClaudeCodeCli(runner, "claude").GetVersionAsync(TestContext.Current.CancellationToken));

        Assert.Equal("claude --version ist fehlgeschlagen: not logged in", exception.Message);
    }

    [Fact]
    public async Task Claude_version_is_trimmed()
    {
        var runner = new StubRunner(new ProcessResult(0, "2.1.335 (Claude Code)\n", ""));

        var version = await new ClaudeCodeCli(runner, "claude").GetVersionAsync(TestContext.Current.CancellationToken);

        Assert.Equal("2.1.335 (Claude Code)", version);
        Assert.Equal(["--version"], runner.Arguments);
    }

    private sealed class StubRunner(ProcessResult result) : IProcessRunner
    {
        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public Task<ProcessResult> RunAsync(HostExecutable executable, IReadOnlyList<string> arguments, TimeSpan timeout, ProcessOptions? options = null, CancellationToken cancellationToken = default)
        {
            Arguments = arguments;
            return Task.FromResult(result);
        }

        public Task<StreamResult> StreamAsync(HostExecutable executable, IReadOnlyList<string> arguments, Action<string> onOutput, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
