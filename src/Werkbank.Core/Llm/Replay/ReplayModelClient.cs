using System.Text.Json;

namespace Werkbank.Core.Llm.Replay;

/// <summary>Contents of a replay file: the model responses in the order they are returned.</summary>
public sealed record ReplayScript(IReadOnlyList<ModelResponse> Responses)
{
    public static ReplayScript Load(string path) => Parse(File.ReadAllText(path));

    public static ReplayScript Parse(string json) =>
        JsonSerializer.Deserialize<ReplayScript>(json, ModelJson.Options)
            ?? throw new InvalidDataException("Die Replay-Datei ist leer.");

    private static readonly JsonSerializerOptions Indented = new(ModelJson.Options) { WriteIndented = true };

    /// <param name="indented">Indented for files that are reviewed and committed.</param>
    public string ToJson(bool indented = false) => JsonSerializer.Serialize(this, indented ? Indented : ModelJson.Options);
}

public sealed class ReplayExhaustedException(int requestNumber, int available)
    : Exception($"Replay erschöpft: Anfrage {requestNumber}, aber nur {available} aufgezeichnete Antworten.");

/// <summary>
/// Backend <c>replay</c> (spec AK-8.1): plays recorded responses in order, without model calls and costs. Records every
/// request it receives, so tests can check what was sent.
/// </summary>
public sealed class ReplayModelClient(ReplayScript script) : IModelClient
{
    private readonly List<ModelRequest> requests = [];

    public IReadOnlyList<ModelRequest> Requests => requests;

    public bool IsExhausted => requests.Count >= script.Responses.Count;

    public static ReplayModelClient FromFile(string path) => new(ReplayScript.Load(path));

    public Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        requests.Add(request);
        if (SystemMessages.CheckPlacement(request.Messages) is { } placement)
        {
            // The real API would answer with a 400; tests must not pass with a request it rejects.
            throw new InvalidOperationException($"Replay: request {requests.Count} would be rejected by the API. {placement}");
        }

        if (requests.Count > script.Responses.Count)
        {
            throw new ReplayExhaustedException(requests.Count, script.Responses.Count);
        }

        var response = script.Responses[requests.Count - 1];
        if (observer is not null)
        {
            foreach (var block in response.Content)
            {
                switch (block)
                {
                    case ThinkingBlock thinking:
                        observer.OnThinkingDelta(thinking.Thinking);
                        break;
                    case TextBlock text:
                        observer.OnTextDelta(text.Text);
                        break;
                    case ToolUseBlock toolUse:
                        observer.OnToolUseStarted(toolUse.Id, toolUse.Name);
                        break;
                    default:
                        break;
                }
            }
        }

        return Task.FromResult(response);
    }
}
