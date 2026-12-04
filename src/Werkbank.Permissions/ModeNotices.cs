using Werkbank.Core.Agent;

namespace Werkbank.Permissions;

/// <summary>
/// What the model is told about the permission mode (spec AK-4.1): at the start and after every change, as a system
/// message in the history; the mode is never in the system prompt (plan.md, section 3).
/// </summary>
public static class ModeNotices
{
    public const string HeadlessSuffix = " This run is headless, so anything that needs approval will be denied.";

    /// <param name="headless">No person can be asked; matters for the modes that ask.</param>
    public static string Text(PermissionMode mode, bool headless) => mode switch
    {
        PermissionMode.Plan =>
            "Permission mode: plan. This mode is read-only: read_file, list_files, search and todo_write work; edit_file, write_file and run_command will be denied. Investigate and propose changes instead of making them.",
        PermissionMode.Default =>
            "Permission mode: default. The user is asked before each file change and each command." + (headless ? HeadlessSuffix : ""),
        PermissionMode.AutoEdit =>
            "Permission mode: auto-edit. File changes run without asking; commands need the user's approval." + (headless ? HeadlessSuffix : ""),
        PermissionMode.Auto =>
            "Permission mode: auto. File changes and commands run without asking, inside the sandbox. Deny rules still apply.",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>Tells the model the mode the session starts in.</summary>
    public static void AnnounceMode(this AgentLoop loop, PermissionGate gate, bool headless)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentNullException.ThrowIfNull(gate);

        loop.Notify(Text(gate.Mode, headless));
    }

    /// <summary>
    /// Switches the mode (<c>/mode</c>): the gate decides by it from now on and records the change in the audit log; the
    /// model hears of it with the next input. Nothing happens if the mode stays the same.
    /// </summary>
    /// <returns>Whether the mode changed.</returns>
    public static bool ChangeMode(this AgentLoop loop, PermissionGate gate, PermissionMode mode, bool headless)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentNullException.ThrowIfNull(gate);

        if (gate.Mode == mode)
        {
            return false;
        }

        gate.ChangeMode(mode);
        loop.Notify(Text(mode, headless));
        return true;
    }
}
