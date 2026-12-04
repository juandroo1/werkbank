using System.Globalization;
using System.Text.Json;

using Spectre.Console;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Sandbox;
using Werkbank.Tools.Files;

namespace Werkbank.Cli.Terminal;

/// <summary>
/// Shows a session in the terminal (spec AK-1.1, AK-1.2): streamed text, thinking as a dimmed summary, one line per
/// tool call, diffs of file changes, live output of commands with their exit code, and the result of every run.
/// Everything from the model or the tools passes <see cref="TerminalText.Clean"/> and goes out as plain text, never
/// as markup (spec AK-1.5). Command output arrives on another thread, so all writes hold a lock.
/// </summary>
public sealed class SessionView(IAnsiConsole console, TimeProvider? time = null) : IAgentObserver, IFileChangeObserver, ICommandOutputObserver
{
    /// <summary>Lines of command output shown live per command; the model gets its own, shortened copy anyway.</summary>
    public const int MaxCommandLines = 100;

    /// <summary>Lines of a diff shown per file change.</summary>
    public const int MaxDiffLines = 200;

    private static readonly Style Dim = new(decoration: Decoration.Dim);
    private static readonly Style ThinkingStyle = new(decoration: Decoration.Dim | Decoration.Italic);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Lock gate = new();
    private Stream current = Stream.None;
    private bool atLineStart = true;
    private int commandLines;
    private bool commandCut;
    private long toolStarted;

    private enum Stream
    {
        None,
        Text,
        Thinking,
        Command,
    }

    public void OnThinkingDelta(string thinking)
    {
        lock (gate)
        {
            if (current != Stream.Thinking)
            {
                StartBlock();
                Write("Denkt: ", ThinkingStyle);
                current = Stream.Thinking;
            }

            Write(TerminalText.Clean(thinking), ThinkingStyle);
        }
    }

    public void OnTextDelta(string text)
    {
        lock (gate)
        {
            if (current != Stream.Text)
            {
                StartBlock();
                current = Stream.Text;
            }

            Write(TerminalText.Clean(text), Style.Plain);
        }
    }

    public void OnRetry(int attempt, Exception reason)
    {
        lock (gate)
        {
            StartBlock();
            WriteLine($"Verbindung unterbrochen, neuer Versuch ({attempt}) …", new Style(Color.Yellow));
            current = Stream.None;
        }
    }

    public void OnToolCallStarted(ToolUseBlock call)
    {
        ArgumentNullException.ThrowIfNull(call);
        lock (gate)
        {
            StartBlock();
            Write("▸ ", new Style(Color.Aqua));
            Write(TerminalText.Clean(call.Name), new Style(Color.Aqua, decoration: Decoration.Bold));
            var summary = Summary(call);
            WriteLine(summary.Length == 0 ? "" : " " + TerminalText.Clean(summary), Style.Plain);
            current = Stream.None;
            commandLines = 0;
            commandCut = false;
            toolStarted = clock.GetTimestamp();
        }
    }

    public void CommandOutput(string chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        lock (gate)
        {
            current = Stream.Command;
            if (commandCut)
            {
                return;
            }

            var text = TerminalText.Clean(chunk);
            var start = 0;
            while (start < text.Length)
            {
                if (commandLines >= MaxCommandLines)
                {
                    EndLine();
                    WriteLine($"… weitere Ausgabe ausgeblendet (mehr als {MaxCommandLines} Zeilen)", Dim);
                    commandCut = true;
                    return;
                }

                var end = text.IndexOf('\n', start);
                if (end < 0)
                {
                    Write(text[start..], Dim);
                    return;
                }

                Write(text[start..(end + 1)], Dim);
                commandLines++;
                start = end + 1;
            }
        }
    }

    public void FileChanged(FileChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (gate)
        {
            StartBlock();
            WriteLine($"{(change.Created ? "Neue Datei" : "Geändert")}: {TerminalText.Clean(change.Path)}", new Style(decoration: Decoration.Bold));
            var lines = TerminalText.Clean(change.Diff).Split('\n');
            var count = lines.Length > 0 && lines[^1].Length == 0 ? lines.Length - 1 : lines.Length;
            foreach (var line in lines.Take(Math.Min(count, MaxDiffLines)))
            {
                WriteLine(line, DiffStyle(line));
            }

            if (count > MaxDiffLines)
            {
                WriteLine($"… {count - MaxDiffLines} weitere Zeilen des Diffs", Dim);
            }

            current = Stream.None;
        }
    }

    public void OnToolCallFinished(ToolUseBlock call, ToolResultBlock result)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(result);
        lock (gate)
        {
            EndLine();
            var firstLine = TerminalText.Clean(result.Content.Split('\n', 2)[0]);
            if (result.IsError)
            {
                WriteLine("✗ " + firstLine, new Style(Color.Red));
            }
            else if (call.Name == RunCommand && firstLine.StartsWith(ExitCodePrefix, StringComparison.Ordinal))
            {
                var exit = firstLine[ExitCodePrefix.Length..];
                var seconds = clock.GetElapsedTime(toolStarted).TotalSeconds;
                WriteLine(
                    string.Create(CultureInfo.InvariantCulture, $"Exit-Code {exit} · {seconds:0.0} s"),
                    new Style(exit.StartsWith('0') && (exit.Length == 1 || exit[1] == ' ') ? Color.Green : Color.Yellow));
            }

            current = Stream.None;
        }
    }

    public void OnCompacted(long tokensBefore, string summary)
    {
        lock (gate)
        {
            StartBlock();
            WriteLine($"Kontext kompaktiert: {Number(tokensBefore)} Tokens durch eine Zusammenfassung ersetzt.", new Style(Color.Yellow));
            current = Stream.None;
        }
    }

    /// <summary>Status and figures of a finished run.</summary>
    public void ShowResult(AgentRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        lock (gate)
        {
            StartBlock();
            switch (result.Status)
            {
                case AgentRunStatus.Completed when result.Truncated:
                    WriteLine("Die Antwort wurde bei max_tokens abgeschnitten.", new Style(Color.Yellow));
                    break;
                case AgentRunStatus.Cancelled:
                    WriteLine("Abgebrochen.", new Style(Color.Yellow));
                    break;
                case AgentRunStatus.MaxTurns:
                    WriteLine($"Nach {result.Turns} Anfragen angehalten (Grenze max_turns).", new Style(Color.Yellow));
                    break;
                case AgentRunStatus.Budget:
                    WriteLine("Das Kostenbudget der Session ist aufgebraucht.", new Style(Color.Red));
                    break;
                case AgentRunStatus.ContextLimit:
                    WriteLine(TerminalText.Clean(result.Error ?? "Die Kontextgrenze ist erreicht."), new Style(Color.Red));
                    break;
                case AgentRunStatus.Refused:
                    var category = result.StopDetails?.Category is { } name ? $" (Kategorie {name})" : "";
                    WriteLine(TerminalText.Clean($"Das Modell hat abgelehnt{category}."), new Style(Color.Red));
                    if (result.StopDetails?.Explanation is { Length: > 0 } explanation)
                    {
                        WriteLine(TerminalText.Clean(explanation), Dim);
                    }

                    break;
                case AgentRunStatus.Error:
                    WriteLine("Fehler: " + TerminalText.Clean(result.Error ?? "unbekannt"), new Style(Color.Red));
                    break;
            }

            WriteLine(Figures(result), Dim);
            current = Stream.None;
        }
    }

    /// <summary>Text the session itself shows: notes, errors, lists. Never text of the model or the tools.</summary>
    public void Info(string text, Style? style = null)
    {
        lock (gate)
        {
            StartBlock();
            WriteLine(TerminalText.Clean(text), style ?? Style.Plain);
            current = Stream.None;
        }
    }

    public static string Number(long value) => value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '\'');

    public static string Cost(decimal? cost, bool estimate) => cost switch
    {
        null => "Kosten unbekannt",
        { } usd => (estimate ? "≈ $" : "$") + usd.ToString("0.00##", CultureInfo.InvariantCulture),
    };

    private const string ExitCodePrefix = "Exit code: ";
    private const string RunCommand = "run_command";

    private static string Figures(AgentRunResult result)
    {
        var tokens = result.Usage.InputTokens + result.Usage.OutputTokens + result.Usage.CacheReadInputTokens + result.Usage.CacheCreationInputTokens;
        var parts = new List<string>
        {
            result.Turns == 1 ? "1 Anfrage" : $"{result.Turns} Anfragen",
            $"{Number(tokens)} Tokens",
            Cost(result.CostUsd, result.CostIsEstimate),
            string.Create(CultureInfo.InvariantCulture, $"{result.Duration.TotalSeconds:0.0} s"),
        };
        if (result.Compactions > 0)
        {
            parts.Add(result.Compactions == 1 ? "1 Kompaktierung" : $"{result.Compactions} Kompaktierungen");
        }

        return string.Join(" · ", parts);
    }

    private static Style DiffStyle(string line) => line switch
    {
        _ when line.StartsWith("+++", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal) => Dim,
        _ when line.StartsWith('+') => new Style(Color.Green),
        _ when line.StartsWith('-') => new Style(Color.Red),
        _ when line.StartsWith("@@", StringComparison.Ordinal) => new Style(Color.Aqua),
        _ => Style.Plain,
    };

    /// <summary>What a tool call is about, in one line: path, pattern, command or number of todos.</summary>
    public static string Summary(ToolUseBlock call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var input = call.Input;
        string? Get(string name) =>
            input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        int? GetInt(string name) =>
            input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
                ? number
                : null;

        var summary = call.Name switch
        {
            "read_file" => Get("path") + (GetInt("start_line") is { } start ? $":{start}-{(GetInt("end_line") is { } end ? end.ToString(CultureInfo.InvariantCulture) : "")}" : ""),
            "list_files" => Get("pattern") + In(Get("path")),
            "search" => Get("regex") + In(Get("path")) + (Get("glob") is { Length: > 0 } glob ? $" ({glob})" : ""),
            "edit_file" or "write_file" => Get("path"),
            RunCommand => FirstLine(Get("command")),
            "todo_write" when input.ValueKind == JsonValueKind.Object && input.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array =>
                items.GetArrayLength() == 1 ? "1 Eintrag" : $"{items.GetArrayLength()} Einträge",
            _ => null,
        };
        return Shorten(summary ?? "", 200);

        static string In(string? path) => path is { Length: > 0 } ? $" in {path}" : "";
    }

    private static string? FirstLine(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var lines = text.Trim().Split('\n');
        return lines.Length == 1 ? lines[0] : lines[0].TrimEnd('\r') + " …";
    }

    private static string Shorten(string text, int length) => text.Length <= length ? text : text[..length] + " …";

    /// <summary>A new block starts on a fresh line, after an empty line if text or thinking came before.</summary>
    private void StartBlock()
    {
        if (current is Stream.Text or Stream.Thinking)
        {
            EndLine();
            console.WriteLine();
        }
        else
        {
            EndLine();
        }
    }

    private void EndLine()
    {
        if (!atLineStart)
        {
            console.WriteLine();
            atLineStart = true;
        }
    }

    private void Write(string text, Style style)
    {
        if (text.Length == 0)
        {
            return;
        }

        console.Write(new Text(text, style));
        atLineStart = text[^1] == '\n';
    }

    private void WriteLine(string text, Style style)
    {
        Write(text, style);
        console.WriteLine();
        atLineStart = true;
    }
}
