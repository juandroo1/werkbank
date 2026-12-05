using Werkbank.Core.Configuration;

namespace Werkbank.Tools.Prompts;

/// <summary>
/// Lines of a prompt that depend on a tool an ablation can leave out (plan.md, decision log): a line starting with
/// <c>[if edit_file] </c> stays only while the tool is there, one starting with <c>[if !edit_file] </c> only while it
/// is left out. The marker itself is removed. Without markers the text is unchanged, so the default prompt stays
/// byte-identical.
/// </summary>
public static class PromptVariants
{
    public static IReadOnlySet<string> None { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <exception cref="InvalidOperationException">A marker names a tool that cannot be left out, or is malformed.</exception>
    public static string Render(string text, IReadOnlySet<string> disabledTools)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(disabledTools);

        var lines = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith("[if ", StringComparison.Ordinal))
            {
                lines.Add(line);
                continue;
            }

            var end = line.IndexOf("] ", StringComparison.Ordinal);
            if (end < 0)
            {
                throw new InvalidOperationException($"Ungültiger Marker in einem Prompt: {line}");
            }

            var condition = line[4..end];
            var negated = condition.StartsWith('!');
            var tool = negated ? condition[1..] : condition;
            if (!WerkbankConfiguration.AblationTools.Contains(tool, StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"Der Marker «[if {condition}]» nennt kein Tool, das sich ausschalten lässt.");
            }

            if (disabledTools.Contains(tool) == negated)
            {
                lines.Add(line[(end + 2)..]);
            }
        }

        return string.Join('\n', lines);
    }
}
