using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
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
    /// <param name="disabledTools">Tools an ablation leaves out (plan.md, section 8); the others do not mention them.</param>
    public static IReadOnlyList<ITool> Create(
        PathGuard guard,
        ReadTracker tracker,
        TodoList todos,
        ISandbox sandbox,
        RuleSet rules,
        IFileChangeObserver? files = null,
        ICommandOutputObserver? commands = null,
        IReadOnlySet<string>? disabledTools = null)
    {
        ArgumentNullException.ThrowIfNull(rules);

        ITool[] all =
        [
            new ReadFileTool(guard, tracker),
            new ListFilesTool(guard, rules.IsHidden),
            new SearchTool(guard, rules.IsHidden),
            new EditFileTool(guard, tracker, files),
            new WriteFileTool(guard, tracker, files),
            new RunCommandTool(sandbox, commands),
            new TodoWriteTool(todos),
        ];
        if (disabledTools is not { Count: > 0 })
        {
            return all;
        }

        return [.. all
            .Where(tool => !disabledTools.Contains(tool.Definition.Name))
            .Select(tool => new DescribedTool(tool, ToolPrompts.Description(tool.Definition.Name, disabledTools)))];
    }

    /// <summary>A tool with the description of an ablation variant.</summary>
    private sealed class DescribedTool(ITool inner, string description) : ITool
    {
        public ToolDefinition Definition { get; } = inner.Definition with { Description = description };

        public Task<ToolOutcome> ExecuteAsync(System.Text.Json.JsonElement input, CancellationToken cancellationToken) =>
            inner.ExecuteAsync(input, cancellationToken);
    }
}
