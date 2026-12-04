namespace Werkbank.Sandbox;

/// <summary>Settings of the sandbox of one session (plan.md, section 6); fixed for the whole session.</summary>
public sealed record SandboxOptions
{
    public const long DefaultWorkspaceLimit = 2L * 1024 * 1024 * 1024;

    public static TimeSpan DefaultTimeout { get; } = TimeSpan.FromSeconds(120);

    public static TimeSpan MaxTimeout { get; } = TimeSpan.FromSeconds(600);

    /// <summary>One of <see cref="SandboxImages.All"/>.</summary>
    public required string Image { get; init; }

    /// <summary>Network only after explicit permission for the session (spec AK-3.3); never in the bench.</summary>
    public bool AllowNetwork { get; init; }

    /// <summary>A command that grows the workspace beyond this is stopped (spec AK-3.2).</summary>
    public long WorkspaceLimit { get; init; } = DefaultWorkspaceLimit;

    /// <summary>How often the workspace is measured while a command runs.</summary>
    public TimeSpan WorkspaceCheckInterval { get; init; } = TimeSpan.FromSeconds(2);
}
