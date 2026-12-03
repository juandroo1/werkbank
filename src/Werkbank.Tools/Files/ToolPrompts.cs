using System.Text.Json;

namespace Werkbank.Tools.Files;

/// <summary>Tool descriptions from <c>prompts/tools/</c>, compiled into the assembly.</summary>
public static class ToolPrompts
{
    public static string Description(string tool)
    {
        var name = $"Werkbank.Prompts.Tools.{tool}.md";
        using var stream = typeof(ToolPrompts).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Tool-Beschreibung {name} fehlt.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }

    internal static JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement.Clone();
}
