using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;

namespace Werkbank.Core.Tests.Llm;

public class SystemMessagesTests
{
    private static readonly ChatMessage User = ChatMessage.User("Los");
    private static readonly ChatMessage System = ChatMessage.System("Permission mode: plan.");
    private static readonly ChatMessage Assistant = new(ChatRole.Assistant, [new TextBlock("Ok.")]);

    public static TheoryData<ChatMessage[], string?> Placements() => new()
    {
        { [User], null },
        { [User, System], null },
        { [User, System, Assistant, User], null },
        { [User, Assistant, User, System], null },
        { [System, User], "Message 1 is a system message; the history cannot start with one." },
        { [User, Assistant, System], "System message 3 follows an assistant message; it must follow a user message." },
        { [User, System, User], "System message 2 is followed by a user message; it must be last or followed by an assistant message." },
        { [User, System, System], "System message 2 is followed by a system message; it must be last or followed by an assistant message." },
    };

    [Theory]
    [MemberData(nameof(Placements))]
    public void Checks_where_a_system_message_may_stand(ChatMessage[] messages, string? expected)
    {
        Assert.Equal(expected, SystemMessages.CheckPlacement(messages));
    }

    [Fact]
    public async Task The_replay_client_refuses_a_request_the_api_would_reject()
    {
        var replay = new ReplayModelClient(new ReplayScript([]));
        var request = new ModelRequest { Model = "claude-sonnet-5-5", System = "System-Prompt", Messages = [User, Assistant, System], Tools = [] };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => replay.SendAsync(request, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("would be rejected by the API", exception.Message, StringComparison.Ordinal);
    }
}
