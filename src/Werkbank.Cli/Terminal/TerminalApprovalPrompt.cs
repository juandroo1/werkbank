using System.Text.Json;

using Spectre.Console;
using Spectre.Console.Rendering;

using Werkbank.Permissions;

namespace Werkbank.Cli.Terminal;

/// <summary>
/// Asks the person before a risky tool call (spec AK-4.2, AK-1.5): a yellow frame with tool and target, then a choice
/// with the arrow keys. The model cannot fake it: its text reaches the terminal without ESC, so it can produce neither
/// colours nor cursor movements, and a typed answer could not select anything here anyway.
/// </summary>
public sealed class TerminalApprovalPrompt(IAnsiConsole console, SessionView view) : IApprovalPrompt
{
    /// <summary>Lines of old and new text shown for <c>edit_file</c>, and of content for <c>write_file</c>.</summary>
    public const int MaxPreviewLines = 30;

    private static readonly Style Dim = new(decoration: Decoration.Dim);

    public enum Choice
    {
        AllowOnce,
        AllowForSession,
        Deny,
        DenyWithReason,
    }

    public static string Label(Choice choice) => choice switch
    {
        Choice.AllowOnce => "Einmal erlauben",
        Choice.AllowForSession => "Für diese Session erlauben",
        Choice.Deny => "Ablehnen",
        _ => "Ablehnen mit Begründung …",
    };

    public async Task<ApprovalAnswer> AskAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The view writes from other threads only while a command runs; tools run one after another, so not now.
        view.Info("");
        console.Write(new Panel(new Rows(Body(request)))
            .Header(new PanelHeader($"[yellow bold] Werkbank fragt: {Markup.Escape(Action(request.Kind))} [/]"))
            .BorderColor(Color.Yellow)
            .Expand());

        var choice = await new SelectionPrompt<Choice>()
            .Title("[yellow bold]Erlauben?[/]")
            .AddChoices(Choice.AllowOnce, Choice.AllowForSession, Choice.Deny, Choice.DenyWithReason)
            .UseConverter(Label)
            .HighlightStyle(new Style(Color.Yellow, decoration: Decoration.Bold))
            .ShowAsync(console, cancellationToken);

        console.Write(new Text($"→ {Label(choice)}\n", Dim));
        return choice switch
        {
            Choice.AllowOnce => ApprovalAnswer.AllowOnce,
            Choice.AllowForSession => ApprovalAnswer.AllowForSession,
            Choice.Deny => ApprovalAnswer.Deny(),
            _ => ApprovalAnswer.Deny(await new TextPrompt<string>("[yellow]Begründung für das Modell:[/]")
                .AllowEmpty()
                .ShowAsync(console, cancellationToken)),
        };
    }

    private static string Action(ToolKind kind) => kind switch
    {
        ToolKind.Edit => "Datei ändern",
        ToolKind.Command => "Befehl in der Sandbox ausführen",
        ToolKind.Read => "Lesen",
        _ => "Unbekanntes Tool",
    };

    private static List<IRenderable> Body(ApprovalRequest request)
    {
        var call = request.Call;
        var rows = new List<IRenderable>
        {
            Line("Tool:  ", call.Name, Style.Plain),
        };
        var target = request.Target ?? SessionView.Summary(call);
        if (target.Length > 0)
        {
            rows.Add(Line(call.Name == "run_command" ? "Befehl: " : "Ziel:  ", target, new Style(decoration: Decoration.Bold)));
        }

        switch (call.Name)
        {
            case "edit_file":
                Preview(rows, Get(call.Input, "old_string"), "- ", new Style(Color.Red));
                Preview(rows, Get(call.Input, "new_string"), "+ ", new Style(Color.Green));
                break;
            case "write_file" when Get(call.Input, "content") is { } content:
                var lines = content.Split('\n').Length - (content.EndsWith('\n') ? 1 : 0);
                rows.Add(new Text($"Inhalt: {lines} Zeilen, {content.Length} Zeichen", Dim));
                Preview(rows, content, "  ", Dim);
                break;
        }

        return rows;
    }

    private static Text Line(string label, string value, Style style) => new(label + TerminalText.Clean(value), style);

    private static void Preview(List<IRenderable> rows, string? text, string prefix, Style style)
    {
        if (text is null)
        {
            return;
        }

        var lines = TerminalText.Clean(text).Split('\n');
        foreach (var line in lines.Take(MaxPreviewLines))
        {
            rows.Add(new Text(prefix + line, style));
        }

        if (lines.Length > MaxPreviewLines)
        {
            rows.Add(new Text($"… {lines.Length - MaxPreviewLines} weitere Zeilen", Dim));
        }
    }

    private static string? Get(JsonElement input, string name) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
