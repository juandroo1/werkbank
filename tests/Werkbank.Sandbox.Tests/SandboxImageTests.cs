using Werkbank.Core.Processes;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// The sandbox images run the smoke projects offline with the restrictions of plan.md, section 6 (spec AK-3.5).
/// Needs Docker and the built images: docker compose --profile sandbox build.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SandboxImageTests : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-image-");

    public async ValueTask DisposeAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            // On Linux, files the agent created belong to UID 1000 and the host user cannot delete them; the agent
            // opens them up first (task 2.4 maps the UID instead).
            await RunInSandboxAsync(SandboxImages.Python, "chmod -R a+rwX /workspace 2>/dev/null; true");
        }

        workspace.Delete(recursive: true);
    }

    public static TheoryData<string, string, string> SmokeProjects => new()
    {
        { "dotnet", SandboxImages.Dotnet, "dotnet test" },
        { "python", SandboxImages.Python, "pytest -q" },
        { "node", SandboxImages.Node, "tsc -p . && node --test" },
    };

    public static TheoryData<string, string> OfflineInstalls => new()
    {
        { SandboxImages.Dotnet, "dotnet new console --output app && dotnet add app package Newtonsoft.Json" },
        { SandboxImages.Python, "pip install requests" },
        { SandboxImages.Node, "npm install left-pad" },
    };

    [Theory]
    [MemberData(nameof(SmokeProjects))]
    public async Task Smoke_project_passes_offline(string language, string image, string command)
    {
        CopySmokeProject(language);

        var result = await RunInSandboxAsync(image, command);

        Assert.True(result.Succeeded, $"Exit {result.ExitCode}\n{result.Stdout}\n{result.Stderr}");
    }

    [Theory]
    [MemberData(nameof(OfflineInstalls))]
    public async Task Packages_outside_the_image_cannot_be_installed(string image, string command)
    {
        var result = await RunInSandboxAsync(image, command);

        Assert.False(result.Succeeded, $"Offline-Installation unerwartet erfolgreich:\n{result.Stdout}");
    }

    [Theory]
    [MemberData(nameof(Images))]
    public async Task Runs_as_agent_with_tools_and_a_read_only_root(string image)
    {
        var result = await RunInSandboxAsync(image, "id -u; id -un; git --version >/dev/null && rg --version >/dev/null && echo tools; touch /etc/werkbank 2>/dev/null || echo read-only");

        Assert.True(result.Succeeded, result.Stderr);
        Assert.Equal(["1000", "agent", "tools", "read-only"], result.Stdout.ReplaceLineEndings("\n").Trim().Split('\n'));
    }

    public static TheoryData<string> Images => [.. SandboxImages.All];

    private void CopySmokeProject(string language)
    {
        var source = Path.Combine(RepositoryRoot(), "sandbox", language, "smoke");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            {
                continue;
            }

            var target = Path.Combine(workspace.FullName, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private async Task<ProcessResult> RunInSandboxAsync(string image, string command)
    {
        if (!OperatingSystem.IsWindows())
        {
            // On Linux hosts the bind mount keeps host ownership; let UID 1000 write (task 2.4 maps the UID instead).
            workspace.UnixFileMode = (UnixFileMode)0b111_111_111;
        }

        string[] arguments =
        [
            "run", "--rm",
            "--network", "none",
            "--cap-drop", "ALL",
            "--security-opt", "no-new-privileges",
            "--pids-limit", "256",
            "--memory", "2g",
            "--cpus", "2",
            "--read-only",
            "--tmpfs", "/tmp:rw,size=512m",
            "--tmpfs", "/home/agent:rw,size=512m,uid=1000,gid=1000",
            "--mount", $"type=bind,source={workspace.FullName},target=/workspace",
            "--workdir", "/workspace",
            image,
            "sh", "-c", command,
        ];

        return await new ProcessRunner().RunAsync(HostExecutable.Docker, arguments, Timeout, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Werkbank.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root with Werkbank.slnx not found.");
    }
}
