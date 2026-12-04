using Werkbank.Core.Processes;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// The sandbox images run the smoke projects offline in a sandbox exactly as Werkbank starts it, with noexec temporary
/// directories (spec AK-3.5, plan.md, section 6). Needs Docker and the built images: docker compose --profile sandbox build.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SandboxImageTests : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-image-");
    private Sandbox? sandbox;

    public async ValueTask DisposeAsync()
    {
        if (sandbox is not null)
        {
            await sandbox.DisposeAsync();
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

    public static TheoryData<string> Images => [.. SandboxImages.All];

    [Theory]
    [MemberData(nameof(SmokeProjects))]
    public async Task Smoke_project_passes_offline(string language, string image, string command)
    {
        CopySmokeProject(language);

        var result = await RunAsync(image, command);

        Assert.True(result is { Status: CommandStatus.Completed, ExitCode: 0 }, $"{result.Status} {result.ExitCode}\n{result.Output}");
    }

    [Theory]
    [MemberData(nameof(OfflineInstalls))]
    public async Task Packages_outside_the_image_cannot_be_installed(string image, string command)
    {
        var result = await RunAsync(image, command);

        Assert.True(result.ExitCode != 0, $"Offline-Installation unerwartet erfolgreich:\n{result.Output}");
    }

    [Theory]
    [MemberData(nameof(Images))]
    public async Task Runs_as_the_sandbox_user_with_tools_and_a_read_only_root(string image)
    {
        var result = await RunAsync(image, "id -u; git --version >/dev/null && rg --version >/dev/null && echo tools; touch /etc/werkbank 2>/dev/null || echo read-only");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal([SandboxUser.ForHost().Uid.ToString(System.Globalization.CultureInfo.InvariantCulture), "tools", "read-only"], result.Output.Trim().Split('\n'));
    }

    [Theory]
    [MemberData(nameof(Images))]
    public async Task Git_trusts_the_workspace_and_normalizes_line_endings_only_when_comparing(string image)
    {
        var result = await RunAsync(image, "git config --system --get-all safe.directory; git config --system --get core.autocrlf; git config --system --get core.safecrlf");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(["/workspace", "input", "false"], result.Output.Trim().Split('\n'));
    }

    private async Task<CommandResult> RunAsync(string image, string command)
    {
        var manager = new SandboxManager(new ProcessRunner());
        sandbox = await manager.StartAsync($"test-{Guid.NewGuid():N}"[..20], workspace.FullName, new SandboxOptions { Image = image }, TestContext.Current.CancellationToken);
        return await sandbox.RunAsync(command, Timeout, cancellationToken: TestContext.Current.CancellationToken);
    }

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
