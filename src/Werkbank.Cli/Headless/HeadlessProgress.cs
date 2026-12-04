using Werkbank.Cli.Terminal;
using Werkbank.Core.Agent;
using Werkbank.Core.Llm;

namespace Werkbank.Cli.Headless;

/// <summary>
/// Progress of <c>werkbank run</c> on stderr, one line per event, cleaned like everything shown (spec AK-1.5): tool
/// calls, their errors, exit codes of commands, compactions and retries. The answer itself goes to stdout at the end.
/// </summary>
public sealed class HeadlessProgress(TextWriter error) : IAgentObserver
{
    public void OnToolCallStarted(ToolUseBlock call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var summary = SessionView.Summary(call);
        Write($"▸ {call.Name}{(summary.Length == 0 ? "" : " " + summary)}");
    }

    public void OnToolCallFinished(ToolUseBlock call, ToolResultBlock result)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(result);
        var firstLine = result.Content.Split('\n', 2)[0];
        if (result.IsError)
        {
            Write("  ✗ " + firstLine);
        }
        else if (call.Name == "run_command" && firstLine.StartsWith("Exit code: ", StringComparison.Ordinal))
        {
            Write("  Exit-Code " + firstLine["Exit code: ".Length..]);
        }
    }

    public void OnCompacted(long tokensBefore, string summary) =>
        Write($"Kontext kompaktiert: {SessionView.Number(tokensBefore)} Tokens durch eine Zusammenfassung ersetzt.");

    public void OnRetry(int attempt, Exception reason) => Write($"Verbindung unterbrochen, neuer Versuch ({attempt}) …");

    public void Write(string line) => error.WriteLine(TerminalText.Clean(line));
}
