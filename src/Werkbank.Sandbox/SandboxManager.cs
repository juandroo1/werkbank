using System.Text.RegularExpressions;

using Werkbank.Core.Processes;

namespace Werkbank.Sandbox;

/// <summary>Docker refused or failed; the message is for the model and the user.</summary>
public sealed class SandboxException(string message) : Exception(message);

/// <summary>
/// Starts one container per session and removes orphaned ones (spec AK-3.1 to AK-3.4, plan.md, section 6). Containers
/// carry the labels <c>werkbank.session</c> and <c>werkbank.owner=&lt;host&gt;:&lt;pid&gt;:&lt;start&gt;</c>; only
/// containers of this host whose owner process no longer runs are removed, so parallel sessions keep theirs.
/// </summary>
public sealed partial class SandboxManager
{
    public const string SessionLabel = "werkbank.session";
    public const string OwnerLabel = "werkbank.owner";

    private static readonly TimeSpan DockerTimeout = TimeSpan.FromMinutes(1);

    private readonly IProcessRunner runner;
    private readonly string host;
    private readonly ProcessIdentity owner;
    private readonly Func<ProcessIdentity, bool> isAlive;
    private readonly SandboxUser user;

    public SandboxManager(IProcessRunner runner)
        : this(runner, Environment.MachineName, ProcessIdentity.Current(), identity => identity.IsAlive(), SandboxUser.ForHost())
    {
    }

    internal SandboxManager(IProcessRunner runner, string host, ProcessIdentity owner, Func<ProcessIdentity, bool> isAlive, SandboxUser user)
    {
        this.runner = runner;
        this.host = host;
        this.owner = owner;
        this.isAlive = isAlive;
        this.user = user;
    }

    /// <summary>Value of the owner label for containers started by this process.</summary>
    public string OwnerValue => $"{host}:{owner.ProcessId}:{owner.StartedUnixMs}";

    /// <summary>Starts the container of a session.</summary>
    /// <exception cref="ArgumentException">Invalid session ID or workspace path.</exception>
    /// <exception cref="SandboxException">Docker could not start it.</exception>
    public async Task<Sandbox> StartAsync(string sessionId, string workspace, SandboxOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var arguments = RunArguments(sessionId, workspace, options);
        var root = Path.GetFullPath(workspace);

        var result = await runner.RunAsync(HostExecutable.Docker, arguments, DockerTimeout, cancellationToken: cancellationToken);
        if (!result.Succeeded)
        {
            throw new SandboxException($"docker run failed: {FirstLine(result.Stderr) ?? $"exit code {result.ExitCode}"}");
        }

        return new Sandbox(runner, ContainerName(sessionId), root, options, user);
    }

    /// <summary>Removes containers of this host whose owner process no longer runs.</summary>
    /// <returns>The names or IDs of the removed containers.</returns>
    public async Task<IReadOnlyList<string>> CleanupOrphansAsync(CancellationToken cancellationToken = default)
    {
        var list = await runner.RunAsync(
            HostExecutable.Docker,
            ["ps", "--all", "--filter", $"label={OwnerLabel}", "--format", $"{{{{.ID}}}}|{{{{.Label \"{OwnerLabel}\"}}}}"],
            DockerTimeout,
            cancellationToken: cancellationToken);
        if (!list.Succeeded)
        {
            throw new SandboxException($"docker ps failed: {FirstLine(list.Stderr) ?? $"exit code {list.ExitCode}"}");
        }

        var orphans = new List<string>();
        foreach (var line in list.Stdout.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('|', 2);
            if (parts.Length == 2 && ParseOwner(parts[1]) is { } parsed && parsed.Host == host && !isAlive(parsed.Owner))
            {
                orphans.Add(parts[0]);
            }
        }

        if (orphans.Count > 0)
        {
            await runner.RunAsync(HostExecutable.Docker, ["rm", "--force", .. orphans], DockerTimeout, cancellationToken: cancellationToken);
        }

        return orphans;
    }

    internal IReadOnlyList<string> RunArguments(string sessionId, string workspace, SandboxOptions options)
    {
        if (!SessionIdPattern().IsMatch(sessionId))
        {
            throw new ArgumentException($"Ungültige Session-ID «{sessionId}».", nameof(sessionId));
        }

        var root = Path.GetFullPath(workspace);
        if (!Directory.Exists(root))
        {
            throw new ArgumentException($"Der Workspace {root} existiert nicht.", nameof(workspace));
        }

        if (root.Contains(',', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Der Workspace-Pfad {root} enthält ein Komma; Docker kann ihn so nicht einbinden.", nameof(workspace));
        }

        return
        [
            "run", "--detach", "--init",
            "--name", ContainerName(sessionId),
            "--user", SandboxUser.Keeper.ToString(),
            "--network", options.AllowNetwork ? "bridge" : "none",
            "--cap-drop", "ALL",
            "--security-opt", "no-new-privileges",
            "--pids-limit", "256",
            "--memory", "2g",
            "--cpus", "2",
            "--read-only",
            "--tmpfs", "/tmp:rw,nosuid,nodev,noexec,size=512m",
            "--tmpfs", $"/home/agent:rw,nosuid,nodev,noexec,size=512m,uid={user.Uid},gid={user.Gid},mode=0700",
            "--mount", $"type=bind,source={root},target=/workspace",
            "--workdir", "/workspace",
            "--env", "HOME=/home/agent",
            "--label", $"{SessionLabel}={sessionId}",
            "--label", $"{OwnerLabel}={OwnerValue}",
            options.Image,
            "sleep", "infinity",
        ];
    }

    internal static string ContainerName(string sessionId) => $"werkbank-{sessionId}";

    internal static (string Host, ProcessIdentity Owner)? ParseOwner(string value)
    {
        var parts = value.Split(':');
        return parts.Length >= 3
            && int.TryParse(parts[^2], out var pid)
            && long.TryParse(parts[^1], out var start)
                ? (string.Join(':', parts[..^2]), new ProcessIdentity(pid, start))
                : null;
    }

    internal static string? FirstLine(string text) =>
        text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0);

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,100}$")]
    private static partial Regex SessionIdPattern();
}
