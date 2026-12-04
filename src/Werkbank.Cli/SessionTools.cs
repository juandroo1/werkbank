using Werkbank.Core.Agent;
using Werkbank.Permissions;
using Werkbank.Sandbox;
using Werkbank.Tools.Files;
using Werkbank.Tools.Paths;
using Werkbank.Tools.Todo;

namespace Werkbank.Cli;

/// <summary>
/// The tools of a session, always in this order: the tool list is part of the transcript, and <c>resume</c> refuses a
/// session whose tools differ (plan.md, section 3).
/// </summary>
public static class SessionTools
{
    /// <param name="rules">Files with a deny rule are left out of list_files and search.</param>
    /// <param name="files">Learns about file changes (diffs in the terminal); null headless.</param>
    /// <param name="commands">Learns about command output while it runs; null headless.</param>
    public static IReadOnlyList<ITool> Create(
        PathGuard guard,
        ReadTracker tracker,
        TodoList todos,
        ISandbox sandbox,
        RuleSet rules,
        IFileChangeObserver? files = null,
        ICommandOutputObserver? commands = null)
    {
        ArgumentNullException.ThrowIfNull(rules);

        return
        [
            new ReadFileTool(guard, tracker),
            new ListFilesTool(guard, rules.IsHidden),
            new SearchTool(guard, rules.IsHidden),
            new EditFileTool(guard, tracker, files),
            new WriteFileTool(guard, tracker, files),
            new RunCommandTool(sandbox, commands),
            new TodoWriteTool(todos),
        ];
    }
}
