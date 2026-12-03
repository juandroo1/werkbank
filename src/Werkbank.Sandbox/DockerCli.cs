using Werkbank.Core.Processes;

namespace Werkbank.Sandbox;

/// <summary>State of the Docker daemon as reported by <c>docker info</c>.</summary>
public sealed record DockerServerInfo(string ServerVersion, string OsType, string Architecture, string OperatingSystem);

/// <summary>Thin wrapper around the Docker CLI (plan.md, section 2). Sandboxes follow in task 2.4.</summary>
public sealed class DockerCli(IProcessRunner runner)
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Version and platform of the daemon.</summary>
    /// <exception cref="HostExecutableNotFoundException">The Docker CLI is not installed.</exception>
    /// <exception cref="InvalidOperationException">The daemon is not reachable.</exception>
    public async Task<DockerServerInfo> GetServerInfoAsync(CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(
            HostExecutable.Docker,
            ["info", "--format", "{{.ServerVersion}}|{{.OSType}}|{{.Architecture}}|{{.OperatingSystem}}"],
            QueryTimeout,
            cancellationToken: cancellationToken);

        var parts = result.Stdout.Trim().Split('|');
        if (!result.Succeeded || parts.Length != 4 || string.IsNullOrWhiteSpace(parts[0]))
        {
            var detail = FirstLine(result.Stderr) ?? $"Exit-Code {result.ExitCode}";
            throw new InvalidOperationException($"Docker-Daemon nicht erreichbar: {detail}");
        }

        return new DockerServerInfo(parts[0], parts[1], parts[2], parts[3]);
    }

    /// <summary>Whether the image exists locally (no pull).</summary>
    public async Task<bool> ImageExistsAsync(string image, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(image);

        var result = await runner.RunAsync(
            HostExecutable.Docker, ["image", "inspect", "--format", "{{.Id}}", image], QueryTimeout, cancellationToken: cancellationToken);
        return result.Succeeded;
    }

    private static string? FirstLine(string text) =>
        text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0);
}
