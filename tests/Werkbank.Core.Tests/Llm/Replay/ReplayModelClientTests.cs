using System.Text.Json;

using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;

namespace Werkbank.Core.Tests.Llm.Replay;

public class ReplayModelClientTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Plays_a_replay_file_in_order_and_records_the_requests()
    {
        var client = ReplayModelClient.FromFile(ReplayPath("read-file-then-answer.json"));
        var first = Request("Was macht Program.cs?");

        var toolCall = await client.SendAsync(first, cancellationToken: Token);
        var second = first with
        {
            Messages = [.. first.Messages, toolCall.ToMessage(), new ChatMessage(ChatRole.User, [new ToolResultBlock("toolu_01", "Console.WriteLine(\"Hallo\");")])],
        };
        var answer = await client.SendAsync(second, cancellationToken: Token);

        Assert.Equal(StopReason.ToolUse, toolCall.StopReason);
        Assert.Equal("src/Program.cs", Assert.Single(toolCall.ToolUses).Input.GetProperty("path").GetString());
        Assert.Equal(new ThinkingBlock("Ich lese zuerst die Datei.", "c2lnLTE="), toolCall.Content[0]);
        Assert.Equal(new TokenUsage(1200, 80, 0, 3000), toolCall.TotalUsage);
        Assert.Equal([new TextBlock("Die Datei gibt «Hallo» aus.")], answer.Content);
        Assert.Equal([first, second], client.Requests);
        Assert.True(client.IsExhausted);
    }

    [Fact]
    public async Task Fails_clearly_when_the_responses_run_out()
    {
        var client = new ReplayModelClient(new ReplayScript([Response(new TextBlock("eins"))]));
        await client.SendAsync(Request("a"), cancellationToken: Token);

        var exception = await Assert.ThrowsAsync<ReplayExhaustedException>(() => client.SendAsync(Request("b"), cancellationToken: Token));

        Assert.Equal("Replay erschöpft: Anfrage 2, aber nur 1 aufgezeichnete Antworten.", exception.Message);
    }

    [Fact]
    public async Task Reports_the_response_to_the_observer()
    {
        var client = new ReplayModelClient(new ReplayScript([
            Response(new ThinkingBlock("plane", "sig"), new TextBlock("Antwort"), new ToolUseBlock("toolu_1", "list_files", Empty)),
        ]));
        var observer = new RecordingObserver();

        await client.SendAsync(Request("a"), observer, Token);

        Assert.Equal(["thinking:plane", "text:Antwort", "tool:toolu_1:list_files"], observer.Events);
    }

    [Fact]
    public async Task Honors_cancellation()
    {
        var client = new ReplayModelClient(new ReplayScript([Response(new TextBlock("eins"))]));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(Request("a"), cancellationToken: new CancellationToken(canceled: true)));

        Assert.Empty(client.Requests);
    }

    [Fact]
    public void Every_block_type_survives_a_json_round_trip()
    {
        var script = new ReplayScript([
            new ModelResponse
            {
                Model = "claude-sonnet-5-5",
                Content =
                [
                    new TextBlock("Text mit «Umlauten» äöü und \"Anführungszeichen\""),
                    new ThinkingBlock("Gedanke", "c2ln+/=="),
                    new RedactedThinkingBlock("ZW5jcnlwdGVk"),
                    new ToolUseBlock("toolu_1", "edit_file", JsonDocument.Parse("""{"path":"a.cs","old_text":"x","new_text":"y"}""").RootElement.Clone()),
                    new ToolUseBlock("toolu_2", "write_file", Empty, "Die Tool-Argumente sind kein gültiges JSON: {"),
                    new ToolResultBlock("toolu_0", "Fehler", IsError: true),
                    new OpaqueBlock(JsonDocument.Parse("""{"type":"fallback","from":{"model":"a"},"to":{"model":"b"}}""").RootElement.Clone()),
                ],
                StopReason = StopReason.Refusal,
                StopDetails = new StopDetails("cyber", "Declined."),
                Usage = [new ModelUsage("claude-sonnet-5-5", new TokenUsage(1, 2, 3, 4)), new ModelUsage("claude-sonnet-5", new TokenUsage(5, 6, 7, 8))],
            },
        ]);

        var json = script.ToJson();
        var restored = ReplayScript.Parse(json);

        Assert.Equal(json, restored.ToJson());
        Assert.Contains("\"stop_reason\":\"refusal\"", json, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"redacted_thinking\"", json, StringComparison.Ordinal);
        var blocks = restored.Responses[0].Content;
        Assert.Equal(script.Responses[0].Content[0], blocks[0]);
        Assert.Equal(script.Responses[0].Content[1], blocks[1]);
        Assert.Equal("fallback", Assert.IsType<OpaqueBlock>(blocks[6]).BlockType);
        Assert.False(Assert.IsType<ToolUseBlock>(blocks[4]).HasValidInput);
    }

    private static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement.Clone();

    private static ModelRequest Request(string text) => new()
    {
        Model = "claude-sonnet-5-5",
        System = "Du bist Werkbank.",
        Messages = [ChatMessage.User(text)],
    };

    private static ModelResponse Response(params ContentBlock[] content) => new()
    {
        Model = "claude-sonnet-5-5",
        Content = content,
        StopReason = StopReason.EndTurn,
        Usage = [new ModelUsage("claude-sonnet-5-5", TokenUsage.Zero)],
    };

    private static string ReplayPath(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "replays", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(name);
    }

    private sealed class RecordingObserver : IModelStreamObserver
    {
        public List<string> Events { get; } = [];

        public void OnTextDelta(string text) => Events.Add($"text:{text}");

        public void OnThinkingDelta(string thinking) => Events.Add($"thinking:{thinking}");

        public void OnToolUseStarted(string id, string name) => Events.Add($"tool:{id}:{name}");
    }
}
