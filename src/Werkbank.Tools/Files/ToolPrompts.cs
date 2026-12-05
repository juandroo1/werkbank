using System.Text.Json;

namespace Werkbank.Tools.Files;

/// <summary>Tool descriptions from <c>prompts/tools/</c>, compiled into the assembly.</summary>
public static class ToolPrompts
{
    /// <param name="disabledTools">Tools an ablation leaves out; lines about them are dropped (plan.md, section 8).</param>
    public static string Description(string tool, IReadOnlySet<string>? disabledTools = null) =>
        Prompts.PromptVariants.Render(Raw(tool), disabledTools ?? Prompts.PromptVariants.None);

    private static string Raw(string tool)
    {
        var name = $"Werkbank.Prompts.Tools.{tool}.md";
        using var stream = typeof(ToolPrompts).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Tool-Beschreibung {name} fehlt.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }

    internal static JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement.Clone();
}
