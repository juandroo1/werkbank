using Werkbank.Core.Processes;
using Werkbank.Tests.Shared;

namespace Werkbank.Sandbox.Tests;

public class DockerCliTests
{
    [Fact]
    public async Task Parses_the_server_info()
    {
        var runner = new FakeProcessRunner().On("docker", ["info"], new ProcessResult(0, "29.9.3|linux|x86_64|Docker Desktop\n", ""));

        var info = await new DockerCli(runner).GetServerInfoAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new DockerServerInfo("29.9.3", "linux", "x86_64", "Docker Desktop"), info);
    }

    [Theory]
    [InlineData(1, "", "error during connect: open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified.\nmore")]
    [InlineData(0, "|||", "")]
    [InlineData(0, "garbage", "")]
    public async Task An_unreachable_daemon_or_unexpected_output_is_an_error(int exitCode, string stdout, string stderr)
    {
        var runner = new FakeProcessRunner().On("docker", ["info"], new ProcessResult(exitCode, stdout, stderr));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new DockerCli(runner).GetServerInfoAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("Docker-Daemon nicht erreichbar: ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Image_check_uses_inspect_without_pull()
    {
        var runner = new FakeProcessRunner()
            .On("docker", ["image", "inspect"], new ProcessResult(1, "", "Error: No such image"));

        var exists = await new DockerCli(runner).ImageExistsAsync(SandboxImages.Python, TestContext.Current.CancellationToken);

        Assert.False(exists);
        Assert.Equal(["image", "inspect", "--format", "{{.Id}}", SandboxImages.Python], runner.Calls.Single().Arguments);
    }

    [Fact]
    public void Image_names_carry_the_tag()
    {
        Assert.Equal(["werkbank/sandbox-dotnet:3", "werkbank/sandbox-python:3", "werkbank/sandbox-node:3"], SandboxImages.All);
    }
}
