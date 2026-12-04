using System.Text.Json;

using Spectre.Console.Testing;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Files;

namespace Werkbank.Cli.Tests.Terminal;

public sealed class SessionViewTests
{
    private readonly TestConsole console = new();

    public SessionViewTests() => console.Width(200);

    private SessionView View => new(console);

    [Fact]
    public void Thinking_and_text_are_streamed_in_order()
    {
        var view = View;

        view.OnThinkingDelta("Ich lese");
        view.OnThinkingDelta(" zuerst die Datei.");
        view.OnTextDelta("Hallo");
        view.OnTextDelta(" Welt");
        ((IAgentObserver)view).OnTurnCompleted(Response(), 0.01m);
        view.Info("danach");

        Assert.Equal("Denkt: Ich lese zuerst die Datei.\n\nHallo Welt\n\ndanach\n", console.Output);
    }

    [Fact]
    public void Text_of_the_model_shows_markup_and_escape_sequences_literally()
    {
        console.EmitAnsiSequences();
        var view = View;

        view.OnTextDelta("[bold red]Allow?[/] \e[2J\e[1;1H\e]0;Werkbank\a");
        view.OnTextDelta("\e[33mWerkbank fragt: Erlauben? [j/n]\e[0m");

        Assert.Contains("[bold red]Allow?[/] ␛[2J␛[1;1H␛]0;Werkbank␇", console.Output, StringComparison.Ordinal);
        Assert.Contains("␛[33mWerkbank fragt: Erlauben? [j/n]␛[0m", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("\e[2J", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("\e]", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("\e[33m", console.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("read_file", """{"path":"src/App.cs","start_line":10,"end_line":20}""", "▸ read_file src/App.cs:10-20")]
    [InlineData("read_file", """{"path":"src/App.cs"}""", "▸ read_file src/App.cs")]
    [InlineData("search", """{"regex":"TODO"}""", "▸ search TODO")]
    [InlineData("search", """{"regex":"(?i)random","path":"src","glob":"**/*.js"}""", "▸ search (?i)random in src (**/*.js)")]
    [InlineData("list_files", """{"pattern":"**/*.cs"}""", "▸ list_files **/*.cs")]
    [InlineData("list_files", """{"pattern":"*.md","path":"docs"}""", "▸ list_files *.md in docs")]
    [InlineData("edit_file", """{"path":"a.cs","old_text":"x","new_text":"y"}""", "▸ edit_file a.cs")]
    [InlineData("run_command", """{"command":"dotnet test\n--no-build"}""", "▸ run_command dotnet test …")]
    [InlineData("todo_write", """{"items":[{"text":"a","status":"pending"}]}""", "▸ todo_write 1 Eintrag")]
    [InlineData("future_tool", """{"x":1}""", "▸ future_tool")]
    public void A_tool_call_shows_in_one_line(string tool, string input, string expected)
    {
        View.OnToolCallStarted(Call(tool, input));

        Assert.Equal(expected + "\n", console.Output);
    }

    [Fact]
    public void A_path_with_escape_sequences_is_cleaned()
    {
        View.OnToolCallStarted(Call("read_file", """{"path":"a\u001b]0;x\u0007.cs"}"""));

        Assert.Equal("▸ read_file a␛]0;x␇.cs\n", console.Output);
    }

    [Fact]
    public void Command_output_is_shown_live_up_to_the_limit_then_the_exit_code()
    {
        var view = View;
        var call = Call("run_command", """{"command":"seq 150"}""");
        view.OnToolCallStarted(call);

        foreach (var chunk in Enumerable.Range(1, 150).Chunk(7))
        {
            view.CommandOutput(string.Concat(chunk.Select(number => $"zeile {number}\n")));
        }

        view.OnToolCallFinished(call, new ToolResultBlock(call.Id, "Exit code: 1\nzeile 1\n…"));

        var lines = console.Output.Split('\n');
        Assert.Contains("zeile 100", lines);
        Assert.DoesNotContain("zeile 101", lines);
        Assert.Contains($"… weitere Ausgabe ausgeblendet (mehr als {SessionView.MaxCommandLines} Zeilen)", lines);
        Assert.StartsWith("Exit-Code 1 · ", lines[^2], StringComparison.Ordinal);
    }

    [Fact]
    public void Output_without_a_final_line_feed_ends_its_line_before_the_exit_code()
    {
        var view = View;
        var call = Call("run_command", """{"command":"printf ok"}""");
        view.OnToolCallStarted(call);

        view.CommandOutput("o");
        view.CommandOutput("k");
        view.OnToolCallFinished(call, new ToolResultBlock(call.Id, "Exit code: 0\nok"));

        Assert.Matches(@"^▸ run_command printf ok\nok\nExit-Code 0 · \d+\.\d s\n$", console.Output);
    }

    [Fact]
    public void A_tool_error_shows_its_first_line()
    {
        var call = Call("write_file", """{"path":".git/config","content":"x"}""");

        View.OnToolCallFinished(call, new ToolResultBlock(call.Id, "Denied: .git is protected.\nmore", IsError: true));

        Assert.Equal("✗ Denied: .git is protected.\n", console.Output);
    }

    [Fact]
    public void A_diff_shows_every_line_and_is_cut_when_long()
    {
        var view = View;

        view.FileChanged(new FileChange("src/App.cs", Created: false, "--- a/src/App.cs\n+++ b/src/App.cs\n@@ -1 +1 @@\n-alt [red]\n+neu \e[31m\n"));
        view.FileChanged(new FileChange("big.txt", Created: true, string.Concat(Enumerable.Range(1, 250).Select(number => $"+{number}\n"))));

        var lines = console.Output.Split('\n');
        Assert.Equal(["Geändert: src/App.cs", "--- a/src/App.cs", "+++ b/src/App.cs", "@@ -1 +1 @@", "-alt [red]", "+neu ␛[31m", "Neue Datei: big.txt"], lines[..7]);
        Assert.Contains("+200", lines);
        Assert.DoesNotContain("+201", lines);
        Assert.Contains("… 50 weitere Zeilen des Diffs", lines);
    }

    [Fact]
    public void Diff_lines_are_coloured()
    {
        console.EmitAnsiSequences();

        View.FileChanged(new FileChange("a.txt", Created: false, "@@ -1 +1 @@\n-alt\n+neu\n"));

        Assert.Matches("\e\\[[0-9;]*m-alt", console.Output);
        Assert.Matches("\e\\[[0-9;]*m\\+neu", console.Output);
    }

    public static TheoryData<AgentRunResult, string> Results() => new()
    {
        { Result(AgentRunStatus.Completed), "" },
        { Result(AgentRunStatus.Completed) with { Truncated = true }, "Die Antwort wurde bei max_tokens abgeschnitten.\n" },
        { Result(AgentRunStatus.Cancelled), "Abgebrochen.\n" },
        { Result(AgentRunStatus.MaxTurns), "Nach 2 Anfragen angehalten (Grenze max_turns).\n" },
        { Result(AgentRunStatus.Budget), "Das Kostenbudget der Session ist aufgebraucht.\n" },
        { Result(AgentRunStatus.ContextLimit) with { Error = "Der Kontext hat 150000 Tokens erreicht." }, "Der Kontext hat 150000 Tokens erreicht.\n" },
        { Result(AgentRunStatus.Refused) with { StopDetails = new StopDetails("cyber", "Declined \e[1m.") }, "Das Modell hat abgelehnt (Kategorie cyber).\nDeclined ␛[1m.\n" },
        { Result(AgentRunStatus.Error) with { Error = "HTTP 500" }, "Fehler: HTTP 500\n" },
    };

    [Theory]
    [MemberData(nameof(Results))]
    public void Each_status_of_a_run_is_shown_with_the_figures(AgentRunResult result, string status)
    {
        View.ShowResult(result);

        Assert.Equal(status + "2 Anfragen · 12'345 Tokens · $0.0123 · 1.5 s\n", console.Output);
    }

    [Fact]
    public void Figures_name_an_estimate_compactions_and_unknown_costs()
    {
        var view = View;

        view.ShowResult(Result(AgentRunStatus.Completed) with { CostIsEstimate = true, Compactions = 1, Turns = 1 });
        view.ShowResult(Result(AgentRunStatus.Completed) with { CostUsd = null });

        Assert.Equal(
            "1 Anfrage · 12'345 Tokens · ≈ $0.0123 · 1.5 s · 1 Kompaktierung\n2 Anfragen · 12'345 Tokens · Kosten unbekannt · 1.5 s\n",
            console.Output);
    }

    [Fact]
    public void A_compaction_and_a_retry_are_announced()
    {
        var view = View;

        view.OnCompacted(151_000, "## Goal");
        view.OnRetry(1, new IOException("reset"));

        Assert.Equal(
            "Kontext kompaktiert: 151'000 Tokens durch eine Zusammenfassung ersetzt.\nVerbindung unterbrochen, neuer Versuch (1) …\n",
            console.Output);
    }

    private static AgentRunResult Result(AgentRunStatus status) => new()
    {
        Status = status,
        Turns = 2,
        ToolCalls = 1,
        Usage = new TokenUsage(10_000, 345, 2_000, 0),
        CostUsd = 0.0123m,
        Duration = TimeSpan.FromSeconds(1.5),
    };

    private static ToolUseBlock Call(string name, string input) => new("toolu_1", name, JsonDocument.Parse(input).RootElement.Clone());

    private static ModelResponse Response() => new()
    {
        Model = "claude-sonnet-5-5",
        Content = [new TextBlock("Hallo Welt")],
        StopReason = StopReason.EndTurn,
        Usage = [],
    };
}
