using System.Runtime.InteropServices;

namespace Werkbank.Sandbox;

/// <summary>
/// The user commands run as in the sandbox (plan.md, section 6): on Linux the calling user, so files in the workspace
/// belong to them; on Docker Desktop 1000, the <c>agent</c> of the images. Never root: a root host user gets 1000.
/// </summary>
public sealed partial record SandboxUser(int Uid, int Gid)
{
    public const int Agent = 1000;

    /// <summary>The user the container itself runs as (<c>nobody</c>), so commands cannot signal init and keeper.</summary>
    public static SandboxUser Keeper { get; } = new(65534, 65534);

    public static SandboxUser ForHost()
    {
        if (!OperatingSystem.IsLinux())
        {
            return new SandboxUser(Agent, Agent);
        }

        var uid = (int)GetUid();
        return uid == 0 ? new SandboxUser(Agent, Agent) : new SandboxUser(uid, (int)GetGid());
    }

    public override string ToString() => $"{Uid}:{Gid}";

    [LibraryImport("libc", EntryPoint = "getuid")]
    private static partial uint GetUid();

    [LibraryImport("libc", EntryPoint = "getgid")]
    private static partial uint GetGid();
}
