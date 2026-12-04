namespace Werkbank.Core.Llm;

/// <summary>
/// Where the API accepts a system message in the history: not first, right after a user message, and last or followed
/// by an assistant message (mid-conversation system messages). The replay client checks every request with it, so
/// tests catch a placement the real API would reject with a 400.
/// </summary>
public static class SystemMessages
{
    /// <returns>Null if every system message is placed correctly, otherwise what is wrong.</returns>
    public static string? CheckPlacement(IReadOnlyList<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        for (var index = 0; index < messages.Count; index++)
        {
            if (messages[index].Role != ChatRole.System)
            {
                continue;
            }

            if (index == 0)
            {
                return "Message 1 is a system message; the history cannot start with one.";
            }

            if (messages[index - 1].Role != ChatRole.User)
            {
                return $"System message {index + 1} follows {Kind(messages[index - 1].Role)}; it must follow a user message.";
            }

            if (index + 1 < messages.Count && messages[index + 1].Role != ChatRole.Assistant)
            {
                return $"System message {index + 1} is followed by {Kind(messages[index + 1].Role)}; it must be last or followed by an assistant message.";
            }
        }

        return null;
    }

    private static string Kind(ChatRole role) => role switch
    {
        ChatRole.User => "a user message",
        ChatRole.Assistant => "an assistant message",
        _ => "a system message",
    };
}
