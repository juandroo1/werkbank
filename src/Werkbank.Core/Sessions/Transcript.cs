using System.Text.Json;

using Werkbank.Core.Llm;

namespace Werkbank.Core.Sessions;

/// <summary>A model response as recorded, with its cost (null if the model had no price).</summary>
public sealed record RecordedResponse(ModelResponse Response, decimal? CostUsd);

/// <summary>A transcript read back: header, history as it was sent, and all model responses.</summary>
public sealed record Transcript
{
    public required SessionStartEvent Header { get; init; }

    /// <summary>The history exactly as it was appended (append-only, plan.md, section 5).</summary>
    public required IReadOnlyList<ChatMessage> Messages { get; init; }

    /// <summary>Every model response in order, including refusals that were not appended.</summary>
    public required IReadOnlyList<RecordedResponse> Responses { get; init; }

    /// <summary>Context of the last request (input + cache read + cache write) since the last compaction; 0 after one.</summary>
    public long ContextTokens { get; init; }

    /// <summary>The audit log of the permissions: <see cref="RulesLoadedEvent"/>, <see cref="PermissionEvent"/> and <see cref="ModeChangedEvent"/> in order.</summary>
    public IReadOnlyList<TranscriptEvent> Audit { get; init; } = [];

    /// <summary>Total cost of the session; null as soon as one response had no price.</summary>
    public decimal? CostUsd => Responses.Aggregate((decimal?)0m, (sum, entry) => sum is { } total && entry.CostUsd is { } add ? total + add : null);

    /// <param name="sessionId">ID the transcript is expected to have.</param>
    /// <param name="content">Complete lines; text after the last line break is a line cut off by a crash and ignored.</param>
    /// <exception cref="SessionException">Not a transcript Werkbank can continue.</exception>
    public static Transcript Parse(string sessionId, string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var lines = content.Split('\n');
        SessionStartEvent? header = null;
        var messages = new List<ChatMessage>();
        var responses = new List<RecordedResponse>();
        var audit = new List<TranscriptEvent>();
        long contextTokens = 0;

        // The last element is empty or a line cut off by a crash.
        for (var index = 0; index < lines.Length - 1; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            var entry = ParseLine(sessionId, line, index + 1);
            switch (entry)
            {
                case SessionStartEvent start when header is null:
                    if (start.Format != SessionStartEvent.CurrentFormat)
                    {
                        throw new SessionException($"Transkript {sessionId} hat das Format {start.Format}; unterstützt wird {SessionStartEvent.CurrentFormat}.");
                    }

                    if (start.SessionId != sessionId)
                    {
                        throw new SessionException($"Transkript {sessionId} gehört zur Session {start.SessionId}.");
                    }

                    header = start;
                    break;
                case SessionStartEvent:
                    throw Broken(sessionId, index + 1, "zweiter Session-Start");
                case not null when header is null:
                    throw Broken(sessionId, index + 1, "erste Zeile ist kein Session-Start");
                case MessageEvent message:
                    messages.Add(message.Message);
                    break;
                case ModelResponseEvent response:
                    responses.Add(new RecordedResponse(response.Response, response.CostUsd));
                    if (response.Appended)
                    {
                        messages.Add(response.Response.ToMessage());
                        contextTokens = response.Response.ContextTokens;
                    }

                    break;
                case CompactionEvent:
                    messages.Clear();
                    contextTokens = 0;
                    break;
                case PermissionEvent or RulesLoadedEvent or ModeChangedEvent:
                    audit.Add(entry);
                    break;
            }
        }

        return header is null
            ? throw new SessionException($"Transkript {sessionId} ist leer.")
            : new Transcript { Header = header, Messages = messages, Responses = responses, Audit = audit, ContextTokens = contextTokens };
    }

    private static TranscriptEvent? ParseLine(string sessionId, string line, int number)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var type = document.RootElement.TryGetProperty("type", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : throw Broken(sessionId, number, "ohne type");
            Type? eventType = type switch
            {
                "session_start" => typeof(SessionStartEvent),
                "message" => typeof(MessageEvent),
                "model_response" => typeof(ModelResponseEvent),
                "tool_call" => typeof(ToolCallEvent),
                "run_end" => typeof(RunEndEvent),
                "session_resumed" => typeof(SessionResumedEvent),
                "permission" => typeof(PermissionEvent),
                "rules_loaded" => typeof(RulesLoadedEvent),
                "mode_changed" => typeof(ModeChangedEvent),
                "compaction" => typeof(CompactionEvent),
                _ => null,
            };
            return eventType is null
                ? null
                : (TranscriptEvent?)document.RootElement.Deserialize(eventType, TranscriptJson.Options)
                    ?? throw Broken(sessionId, number, "leer");
        }
        catch (JsonException exception)
        {
            throw Broken(sessionId, number, exception.Message);
        }
    }

    private static SessionException Broken(string sessionId, int line, string detail) =>
        new($"Transkript {sessionId} ist beschädigt (Zeile {line}: {detail}).");
}
