using Werkbank.Core.Processes;
using Werkbank.Tests.Shared;

namespace Werkbank.Sandbox.Tests;

/// <summary>The docker commands of the sandbox, checked with a fake process runner (no Docker needed).</summary>
public sealed class SandboxManagerTests : IDisposable
{
    private const string Session = "20261204-101500-abc123";

    private static readonly ProcessIdentity Self = new(4242, 1_796_000_000_000);

    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-manager-");
    private readonly FakeProcessRunner runner = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => workspace.Delete(recursive: true);

    [Fact]
    public void The_container_gets_every_restriction_of_the_plan()
    {
        var arguments = Manager(new SandboxUser(1001, 121)).RunArguments(Session, workspace.FullName, new SandboxOptions { Image = SandboxImages.Python });

        Assert.Equal(
            [
                "run", "--detach", "--init",
                "--name", $"werkbank-{Session}",
                "--user", "65534:65534",
                "--network", "none",
                "--cap-drop", "ALL",
                "--security-opt", "no-new-privileges",
                "--pids-limit", "256",
                "--memory", "2g",
                "--cpus", "2",
                "--read-only",
                "--tmpfs", "/tmp:rw,nosuid,nodev,noexec,size=512m",
                "--tmpfs", "/home/agent:rw,nosuid,nodev,noexec,size=512m,uid=1001,gid=121,mode=0700",
                "--mount", $"type=bind,source={workspace.FullName},target=/workspace",
                "--workdir", "/workspace",
                "--env", "HOME=/home/agent",
                "--label", $"werkbank.session={Session}",
                "--label", "werkbank.owner=host-a:4242:1796000000000",
                SandboxImages.Python,
                "sleep", "infinity",
            ],
            arguments);
    }

    [Fact]
    public void Network_only_when_allowed()
    {
        var arguments = Manager().RunArguments(Session, workspace.FullName, new SandboxOptions { Image = SandboxImages.Node, AllowNetwork = true });

        Assert.Equal("bridge", arguments[arguments.ToList().IndexOf("--network") + 1]);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("a b")]
    [InlineData("")]
    public void Invalid_session_ids_are_refused(string sessionId)
    {
        Assert.Throws<ArgumentException>(() => Manager().RunArguments(sessionId, workspace.FullName, new SandboxOptions { Image = SandboxImages.Python }));
    }

    [Fact]
    public void A_workspace_with_a_comma_or_one_that_is_missing_is_refused()
    {
        var comma = Directory.CreateDirectory(Path.Join(workspace.FullName, "a,b")).FullName;

        Assert.Throws<ArgumentException>(() => Manager().RunArguments(Session, comma, new SandboxOptions { Image = SandboxImages.Python }));
        Assert.Throws<ArgumentException>(() => Manager().RunArguments(Session, Path.Join(workspace.FullName, "missing"), new SandboxOptions { Image = SandboxImages.Python }));
    }

    [Fact]
    public void The_sandbox_user_is_never_root()
    {
        var user = SandboxUser.ForHost();

        Assert.NotEqual(0, user.Uid);
        if (!OperatingSystem.IsLinux())
        {
            Assert.Equal(new SandboxUser(1000, 1000), user);
        }
    }

    [Fact]
    public async Task A_failed_start_is_a_sandbox_exception()
    {
        runner.On("docker", ["run"], new ProcessResult(125, "", "docker: Error response from daemon: No such image.\n"));

        var exception = await Assert.ThrowsAsync<SandboxException>(() =>
            Manager().StartAsync(Session, workspace.FullName, new SandboxOptions { Image = SandboxImages.Python }, Token));

        Assert.Equal("docker run failed: docker: Error response from daemon: No such image.", exception.Message);
    }

    [Fact]
    public async Task Cleanup_removes_only_dead_owners_of_this_host()
    {
        var dead = new ProcessIdentity(1, 1);
        runner.On("docker", ["ps"], new ProcessResult(0, string.Join('\n',
            "c-dead|host-a:1:1",
            "c-self|host-a:4242:1796000000000",
            "c-other-host|host-b:1:1",
            "c-broken|nonsense",
            "c-ipv6-host|fe80::1:1:1"), ""));
        runner.On("docker", ["rm"], new ProcessResult(0, "", ""));
        var manager = new SandboxManager(runner, "host-a", Self, identity => identity != dead, new SandboxUser(1000, 1000));

        var removed = await manager.CleanupOrphansAsync(Token);

        Assert.Equal(["c-dead"], removed);
        Assert.Equal(["rm", "--force", "c-dead"], runner.Calls[^1].Arguments);
        Assert.Equal(["ps", "--all", "--filter", "label=werkbank.owner", "--format", "{{.ID}}|{{.Label \"werkbank.owner\"}}"], runner.Calls[0].Arguments);
    }

    [Fact]
    public async Task Cleanup_without_orphans_removes_nothing()
    {
        runner.On("docker", ["ps"], new ProcessResult(0, "c-self|host-a:4242:1796000000000\n", ""));

        Assert.Empty(await Manager().CleanupOrphansAsync(Token));
        Assert.Single(runner.Calls);
    }

    [Fact]
    public void The_running_test_process_is_alive_and_a_wrong_start_time_is_not()
    {
        var current = ProcessIdentity.Current();

        Assert.True(current.IsAlive());
        Assert.False((current with { StartedUnixMs = current.StartedUnixMs - 60_000 }).IsAlive());
        Assert.False(new ProcessIdentity(int.MaxValue, 0).IsAlive());
    }

    [Theory]
    [InlineData("App.csproj", "dotnet")]
    [InlineData("src/App/App.csproj", "dotnet")]
    [InlineData("Werkbank.slnx", "dotnet")]
    [InlineData("package.json", "node")]
    [InlineData("src/add.ts", "node")]
    [InlineData("test_smoke.py", "python")]
    [InlineData("README.md", "python")]
    public void The_image_follows_the_workspace(string file, string language)
    {
        var path = Path.Join(workspace.FullName, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");

        Assert.Equal($"werkbank/sandbox-{language}:{SandboxImages.Tag}", SandboxImages.ForWorkspace(workspace.FullName));
    }

    [Fact]
    public void Each_image_names_its_language()
    {
        Assert.Equal(".NET (C#)", SandboxImages.Language(SandboxImages.Dotnet));
        Assert.Equal("Python", SandboxImages.Language(SandboxImages.Python));
        Assert.Equal("JavaScript/TypeScript (Node.js)", SandboxImages.Language(SandboxImages.Node));
        Assert.Throws<ArgumentException>(() => SandboxImages.Language("alpine:3"));
    }

    private SandboxManager Manager(SandboxUser? user = null) =>
        new(runner, "host-a", Self, _ => true, user ?? new SandboxUser(1000, 1000));
}
