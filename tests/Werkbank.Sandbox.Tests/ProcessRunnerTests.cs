using Werkbank.Core.Processes;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// Stdin, environment and working directory of the real <see cref="ProcessRunner"/>. Docker is the only host program
/// tests may start, so the checks go through a sandbox image. Needs Docker and the built images.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProcessRunnerTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("werkbank-runner-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task Writes_stdin_and_closes_it()
    {
        var result = await RunAsync(["run", "--rm", "-i", "--network", "none", SandboxImages.Python, "cat"], new ProcessOptions("Zeile 1\nUmlaute äöü «»\n"));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("Zeile 1\nUmlaute äöü «»\n", result.Stdout);
    }

    [Fact]
    public async Task Replaces_the_environment()
    {
        var environment = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => entry.Value as string ?? "");
        environment["WERKBANK_RUNNER_TEST"] = "gesetzt";

        // "-e NAME" without a value passes the variable from the environment of the docker client.
        var result = await RunAsync(
            ["run", "--rm", "--network", "none", "-e", "WERKBANK_RUNNER_TEST", SandboxImages.Python, "printenv", "WERKBANK_RUNNER_TEST"],
            new ProcessOptions(Environment: environment));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("gesetzt", result.Stdout.Trim());
    }

    [Fact]
    public async Task Starts_in_the_working_directory()
    {
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "vars.env"), "WERKBANK_FROM_FILE=aus-dem-ordner\n", TestContext.Current.CancellationToken);

        // --env-file is resolved relative to the working directory of the docker client.
        var result = await RunAsync(
            ["run", "--rm", "--network", "none", "--env-file", "vars.env", SandboxImages.Python, "printenv", "WERKBANK_FROM_FILE"],
            new ProcessOptions(WorkingDirectory: directory.FullName));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("aus-dem-ordner", result.Stdout.Trim());
    }

    private static Task<ProcessResult> RunAsync(string[] arguments, ProcessOptions options) =>
        new ProcessRunner().RunAsync(HostExecutable.Docker, arguments, Timeout, options, TestContext.Current.CancellationToken);
}
