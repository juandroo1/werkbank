namespace Werkbank.Permissions;

/// <summary>The permission modes (spec AK-4.1).</summary>
public enum PermissionMode
{
    /// <summary>Read only: no write tools, no run_command.</summary>
    Plan,

    /// <summary>Asks before edits and commands.</summary>
    Default,

    /// <summary>Edits without asking, commands with.</summary>
    AutoEdit,

    /// <summary>Everything without asking, inside the sandbox; deny rules still apply.</summary>
    Auto,
}

public static class PermissionModes
{
    /// <summary>The name as on the command line: plan, default, auto-edit, auto.</summary>
    public static string Name(this PermissionMode mode) => mode switch
    {
        PermissionMode.Plan => "plan",
        PermissionMode.Default => "default",
        PermissionMode.AutoEdit => "auto-edit",
        PermissionMode.Auto => "auto",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static bool TryParse(string? value, out PermissionMode mode)
    {
        foreach (var candidate in Enum.GetValues<PermissionMode>())
        {
            if (string.Equals(candidate.Name(), value?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                mode = candidate;
                return true;
            }
        }

        mode = PermissionMode.Default;
        return false;
    }
}

/// <summary>What a tool does, for the permissions.</summary>
public enum ToolKind
{
    /// <summary>Reads the workspace; allowed in every mode unless a deny rule matches.</summary>
    Read,

    /// <summary>Changes files in the workspace.</summary>
    Edit,

    /// <summary>Runs a command in the sandbox; also every tool that is not known.</summary>
    Command,
}

public static class ToolKinds
{
    private static readonly Dictionary<string, ToolKind> Known = new(StringComparer.Ordinal)
    {
        ["read_file"] = ToolKind.Read,
        ["list_files"] = ToolKind.Read,
        ["search"] = ToolKind.Read,
        ["todo_write"] = ToolKind.Read,
        ["edit_file"] = ToolKind.Edit,
        ["write_file"] = ToolKind.Edit,
        ["run_command"] = ToolKind.Command,
    };

    /// <summary>Tools whose <c>path</c> is optional and defaults to the workspace root; path rules apply to them without one.</summary>
    public static bool ListsWorkspace(string tool) => tool is "list_files" or "search";

    /// <summary>The kind of a tool; unknown tools count as commands, so they are asked about (fail safe).</summary>
    public static ToolKind Of(string tool) => Known.GetValueOrDefault(tool, ToolKind.Command);
}
