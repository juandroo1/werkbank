using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Sessions;
using Werkbank.Tests.Shared;

namespace Werkbank.Cli.Tests;

public sealed class RecordCommandTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "werkbank-record-" + Guid.NewGuid().ToString("N"));

    public RecordCommandTests()
    {
        Store = new SessionStore(Path.Combine(directory, "sessions"));
    }

    private SessionStore Store { get; }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Writes_the_replay_file_and_warns_about_personal_data()
    {
        var sessionId = await RecordedSessionAsync();
        var target = Path.Combine(directory, "replay.json");

        var (exitCode, output, _) = await RunAsync("record", sessionId, "--output", target);

        Assert.Equal(ExitCodes.Ok, exitCode);
        Assert.Contains($"Replay mit 1 Antworten geschrieben: {target}", output, StringComparison.Ordinal);
        Assert.Contains("persönliche Daten", output, StringComparison.Ordinal);
        var script = ReplayScript.Load(target);
        Assert.Equal([new TextBlock("Hallo aus dem Transkript.")], Assert.Single(script.Responses).Content);
    }

    [Fact]
    public async Task Does_not_overwrite_without_force()
    {
        var sessionId = await RecordedSessionAsync();
        var target = Path.Combine(directory, "replay.json");
        await File.WriteAllTextAsync(target, "alt", TestContext.Current.CancellationToken);

        var (refused, _, error) = await RunAsync("record", sessionId, "-o", target);
        Assert.Equal("alt", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        var (forced, _, _) = await RunAsync("record", sessionId, "-o", target, "--force");

        Assert.Equal(ExitCodes.Error, refused);
        Assert.Contains("--force", error, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Ok, forced);
        Assert.Single(ReplayScript.Load(target).Responses);
    }

    [Theory]
    [InlineData("20261203-142501-a1b2c3", "nicht gefunden")]
    [InlineData("../../etc/passwd", "keine gültige Session-ID")]
    public async Task Reports_unusable_session_ids(string sessionId, string message)
    {
        var (exitCode, _, error) = await RunAsync("record", sessionId, "-o", Path.Combine(directory, "x.json"));

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "x.json")));
    }

    private async Task<string> RecordedSessionAsync()
    {
        var options = new AgentOptions { Model = "claude-sonnet-5-5", SystemPrompt = "System" };
        var tools = new ToolDispatcher([], AllowAllGate.Instance);
        var model = new ReplayModelClient(new ReplayScript([
            new ModelResponse
            {
                Model = "claude-sonnet-5-5",
                Content = [new TextBlock("Hallo aus dem Transkript.")],
                StopReason = StopReason.EndTurn,
                Usage = [new ModelUsage("claude-sonnet-5-5", new TokenUsage(10, 5, 0, 0))],
            },
        ]));
        using var writer = Store.Create(LlmBackend.Replay, "/work/repo", options, tools.Definitions);
        await new AgentLoop(model, tools, options, ModelPricing.Default, writer).RunAsync("Hallo", cancellationToken: TestContext.Current.CancellationToken);
        return writer.SessionId;
    }

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var configuration = WerkbankConfiguration.Load(new Dictionary<string, string?>(), []);
        var exitCode = await WerkbankCli.RunAsync(args, output, error, configuration, new FakeProcessRunner(), Store, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }
}
