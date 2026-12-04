using System.Text.Json;

namespace Werkbank.Core.Llm;

/// <summary>
/// Append-only check (spec AK-5.4, plan.md, section 5): a request keeps system prompt, tools and every earlier message
/// byte for byte and only adds at the end. Tests run it over consecutive requests of long sessions.
/// </summary>
public static class RequestHistory
{
    /// <returns>Null if <paramref name="next"/> extends <paramref name="previous"/>, otherwise what changed.</returns>
    public static string? CheckAppendOnly(ModelRequest previous, ModelRequest next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);

        if (previous.System != next.System)
        {
            return "The system prompt changed.";
        }

        if (Json(previous.Tools) != Json(next.Tools))
        {
            return "The tool list changed.";
        }

        if (next.Messages.Count < previous.Messages.Count)
        {
            return $"The history shrank from {previous.Messages.Count} to {next.Messages.Count} messages.";
        }

        for (var index = 0; index < previous.Messages.Count; index++)
        {
            if (Json(previous.Messages[index]) != Json(next.Messages[index]))
            {
                return $"Message {index + 1} changed.";
            }
        }

        return null;
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, ModelJson.Options);
}
