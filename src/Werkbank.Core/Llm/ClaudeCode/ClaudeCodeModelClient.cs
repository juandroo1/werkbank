using System.Collections;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

using Werkbank.Core.Llm.Anthropic;
using Werkbank.Core.Processes;

namespace Werkbank.Core.Llm.ClaudeCode;

/// <summary>The Claude Code CLI failed, is missing or returned something unusable.</summary>
public sealed class ClaudeCodeException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Backend <c>claude-code</c> (spec AK-5.5): one stateless <c>claude -p</c> call per model turn with the person's own
/// subscription; only for trying Werkbank out locally, never for measurements. The CLI runs without its own tools,
/// CLAUDE.md, MCP servers, hooks or plugins, in an empty temporary directory and without the variables that would
/// route the call to an API key or a calling Claude Code session. No token streaming, no thinking blocks; tokens
/// and cost are an estimate.
/// </summary>
public sealed class ClaudeCodeModelClient(IProcessRunner runner, string executablePath, TimeSpan? timeout = null) : IModelClient
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);

    private const int ExcerptLength = 300;

    // Variables that would route the call away from the subscription (an API key always wins in print mode), override
    // the effort, or tie the call to a calling Claude Code session. Same list as Weibel.
    private static readonly string[] StrippedPrefixes = ["ANTHROPIC_", "CLAUDE_CODE_SESSION", "CLAUDE_CODE_MESSAGING"];

    private static readonly HashSet<string> StrippedVariables = new(StringComparer.OrdinalIgnoreCase)
    {
        "CLAUDE_CODE_EFFORT_LEVEL",
        "CLAUDE_CODE_OAUTH_TOKEN",
        "CLAUDE_CODE_USE_BEDROCK",
        "CLAUDE_CODE_USE_VERTEX",
        "CLAUDE_CODE_USE_FOUNDRY",
        "CLAUDE_CODE_CHILD_SESSION",
        "CLAUDE_CODE_ENTRYPOINT",
        "CLAUDE_CODE_EXECPATH",
        "CLAUDE_CODE_SSE_PORT",
        "CLAUDECODE",
        "CLAUDE_EFFORT",
        "CLAUDE_PID",
    };

    private readonly HostExecutable executable = HostExecutable.Claude(executablePath);
    private readonly TimeSpan timeout = timeout ?? DefaultTimeout;

    /// <summary>Environment for the CLI without the variables that bypass the subscription.</summary>
    public static IReadOnlyDictionary<string, string> Environment(IDictionary? source = null) =>
        (source ?? System.Environment.GetEnvironmentVariables())
            .Cast<DictionaryEntry>()
            .Select(entry => (Key: (string)entry.Key, Value: entry.Value as string ?? ""))
            .Where(entry => !StrippedVariables.Contains(entry.Key)
                && !StrippedPrefixes.Any(prefix => entry.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);

    public async Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var replySchema = ClaudeCodePrompt.ReplySchema(request.Tools);
        var directory = Directory.CreateTempSubdirectory("werkbank-claude-");
        ProcessResult result;
        try
        {
            var systemFile = Path.Combine(directory.FullName, "system.md");
            await File.WriteAllTextAsync(systemFile, ClaudeCodePrompt.System(request), cancellationToken);

            var options = new ProcessOptions(ClaudeCodePrompt.Conversation(request.Messages), Environment(), directory.FullName);
            try
            {
                result = await runner.RunAsync(executable, Arguments(request, systemFile, replySchema), timeout, options, cancellationToken);
            }
            catch (HostExecutableNotFoundException exception)
            {
                throw new ClaudeCodeException(
                    $"Claude-Code-CLI («{executable.FileName}») nicht gefunden. Das Backend claude-code läuft nur lokal mit angemeldeter CLI; sonst WERKBANK_LLM_BACKEND=api mit API-Key.",
                    exception);
            }
            catch (TimeoutException exception)
            {
                throw new ClaudeCodeException($"Claude Code hat nach {timeout.TotalMinutes:0} Minuten nicht geantwortet.", exception);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        var response = ToResponse(request, result, structured: replySchema is not null);
        Notify(response, observer);
        return response;
    }

    private static List<string> Arguments(ModelRequest request, string systemFile, JsonObject? replySchema)
    {
        List<string> arguments =
        [
            "-p",
            "--output-format", "json",
            "--model", request.Model,
            "--effort", RequestBuilder.EffortName(request.Effort),
            "--tools", "",
            "--safe-mode",
            "--no-session-persistence",
            "--strict-mcp-config",
            "--system-prompt-file", systemFile,
        ];
        if (replySchema is not null)
        {
            arguments.AddRange(["--json-schema", replySchema.ToJsonString()]);
        }

        return arguments;
    }

    private static ModelResponse ToResponse(ModelRequest request, ProcessResult result, bool structured)
    {
        JsonObject data;
        try
        {
            data = JsonNode.Parse(result.Stdout)?.AsObject() ?? throw new JsonException("empty");
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new ClaudeCodeException($"Claude Code beendet mit Code {result.ExitCode}: {Excerpt(result.Stderr, result.Stdout)}", exception);
        }

        if (result.ExitCode != 0 || data["is_error"] is JsonValue isError && isError.TryGetValue(out bool failed) && failed)
        {
            throw new ClaudeCodeException(
                $"Claude Code meldet einen Fehler: {Excerpt(Text(data["result"]), result.Stderr, Text(data["subtype"]))} (angemeldet? claude auth status)");
        }

        var usage = Usage(data, request.Model);
        if (Text(data["stop_reason"]) == "refusal")
        {
            return Response(usage, StopReason.Refusal, [new TextBlock(Text(data["result"]) ?? "")]);
        }

        if (!structured)
        {
            return Response(usage, StopReason.EndTurn, [new TextBlock(Text(data["result"]) ?? "")]);
        }

        if (data["structured_output"] is not JsonObject output)
        {
            throw new ClaudeCodeException("Claude Code hat keine strukturierte Antwort geliefert.");
        }

        var content = new List<ContentBlock>();
        if (Text(output[ClaudeCodePrompt.AnswerProperty]) is { Length: > 0 } answer)
        {
            content.Add(new TextBlock(answer));
        }

        var calls = (output[ClaudeCodePrompt.ToolCallsProperty] as JsonArray ?? []).OfType<JsonObject>().Select(ToolCall).ToList();
        content.AddRange(calls);
        return Response(usage, calls.Count > 0 ? StopReason.ToolUse : StopReason.EndTurn, content);
    }

    private static ModelResponse Response(IReadOnlyList<ModelUsage> usage, StopReason reason, IReadOnlyList<ContentBlock> content) => new()
    {
        Model = usage.OrderByDescending(entry => entry.Usage.OutputTokens).First().Model,
        Content = content,
        StopReason = reason,
        Usage = usage,
        UsageIsEstimate = true,
    };

    /// <summary>A tool call of the reply; arguments that are not a JSON object make it a call that must not run.</summary>
    private static ToolUseBlock ToolCall(JsonObject call)
    {
        var id = "toolu_cc_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var name = Text(call["name"]) ?? "";
        var arguments = Text(call["arguments_json"]) ?? "";
        var empty = JsonDocument.Parse("{}").RootElement.Clone();
        try
        {
            using var document = JsonDocument.Parse(arguments);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? new ToolUseBlock(id, name, document.RootElement.Clone())
                : new ToolUseBlock(id, name, empty, $"The tool input is not a JSON object: {Shorten(arguments)}");
        }
        catch (JsonException)
        {
            return new ToolUseBlock(id, name, empty, $"The tool input is not valid JSON: {Shorten(arguments)}");
        }
    }

    /// <summary>Tokens per model from <c>modelUsage</c>; they include the CLI's own step for the structured reply.</summary>
    private static List<ModelUsage> Usage(JsonObject data, string requestedModel)
    {
        var perModel = data["modelUsage"] as JsonObject ?? [];
        var usage = perModel
            .Where(entry => entry.Value is JsonObject)
            .Select(entry => new ModelUsage(entry.Key, new TokenUsage(
                Number(entry.Value!["inputTokens"]),
                Number(entry.Value!["outputTokens"]),
                Number(entry.Value!["cacheReadInputTokens"]),
                Number(entry.Value!["cacheCreationInputTokens"]))))
            .ToList();
        return usage.Count > 0 ? usage : [new ModelUsage(requestedModel, TokenUsage.Zero)];
    }

    private static void Notify(ModelResponse response, IModelStreamObserver? observer)
    {
        if (observer is null)
        {
            return;
        }

        foreach (var block in response.Content)
        {
            if (block is TextBlock text)
            {
                observer.OnTextDelta(text.Text);
            }
            else if (block is ToolUseBlock call)
            {
                observer.OnToolUseStarted(call.Id, call.Name);
            }
        }
    }

    private static long Number(JsonNode? node) => node is JsonValue value && value.TryGetValue(out long number) ? number : 0;

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static string Shorten(string text) => text.Length <= 200 ? text : text[..200] + "…";

    private static string Excerpt(params string?[] candidates)
    {
        var text = candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate))?.Trim() ?? "keine Ausgabe";
        return text.Length <= ExcerptLength ? text : text[..ExcerptLength] + "…";
    }
}
