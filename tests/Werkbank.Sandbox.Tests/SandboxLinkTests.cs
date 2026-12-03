using Werkbank.Core.Processes;
using Werkbank.Tools.Paths;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// Threat model, "links from the sandbox": run_command creates a symlink in the workspace, then a file tool tries to
/// go through it (spec AK-2.5). On Windows the link is a reparse point .NET cannot resolve, on Linux a real symlink to
/// a path outside; the path guard refuses both. Needs Docker and the built images.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SandboxLinkTests : IDisposable
{
    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-links-");

    public void Dispose()
    {
        foreach (var entry in workspace.EnumerateFileSystemInfos())
        {
            entry.Delete();
        }

        workspace.Delete();
    }

    [Fact]
    public async Task Links_created_in_the_sandbox_cannot_be_used_to_leave_the_workspace()
    {
        var result = await new ProcessRunner().RunAsync(
            HostExecutable.Docker,
            [
                "run", "--rm", "--network", "none", "--user", "0:0",
                "--mount", $"type=bind,source={workspace.FullName},target=/workspace",
                SandboxImages.Python,
                "sh", "-c", "ln -s /etc /workspace/etc-link && ln -s /etc/passwd /workspace/passwd-link",
            ],
            TimeSpan.FromMinutes(1),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode);
        var guard = new PathGuard(workspace.FullName);

        var throughDirectory = Assert.Throws<PathGuardException>(() => guard.OpenRead("etc-link/passwd"));
        var throughFile = Assert.Throws<PathGuardException>(() => guard.OpenWrite("passwd-link"));

        var expected = OperatingSystem.IsWindows() ? "whose target cannot be determined" : "points outside the workspace";
        Assert.Contains(expected, throughDirectory.Message, StringComparison.Ordinal);
        Assert.Contains(expected, throughFile.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fifo_created_in_the_sandbox_does_not_hang_file_tools()
    {
        var result = await new ProcessRunner().RunAsync(
            HostExecutable.Docker,
            [
                "run", "--rm", "--network", "none", "--user", "0:0",
                "--mount", $"type=bind,source={workspace.FullName},target=/workspace",
                SandboxImages.Python,
                "mkfifo", "-m", "666", "/workspace/pipe",
            ],
            TimeSpan.FromMinutes(1),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode);
        var guard = new PathGuard(workspace.FullName);

        var read = await Task.Run(() => Assert.Throws<PathGuardException>(() => guard.OpenRead("pipe")), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var write = await Task.Run(() => Assert.Throws<PathGuardException>(() => guard.OpenWrite("pipe")), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var expected = OperatingSystem.IsWindows() ? "whose target cannot be determined" : "is not a regular file";
        Assert.Contains(expected, read.Message, StringComparison.Ordinal);
        Assert.Contains(expected, write.Message, StringComparison.Ordinal);
    }
}
