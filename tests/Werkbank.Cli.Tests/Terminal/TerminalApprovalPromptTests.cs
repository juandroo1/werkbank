using System.Text.Json;

using Spectre.Console.Testing;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Llm;
using Werkbank.Permissions;
using Werkbank.Tools.Files;
using Werkbank.Tools.Paths;

namespace Werkbank.Cli.Tests.Terminal;

public sealed class TerminalApprovalPromptTests
{
    private readonly TestConsole console = new();

    public TerminalApprovalPromptTests()
    {
        console.Interactive();
        console.Width(120);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TerminalApprovalPrompt Prompt => new(console, new SessionView(console));

    [Fact]
    public async Task Enter_allows_once()
    {
        console.Input.PushKey(ConsoleKey.Enter);

        var answer = await Prompt.AskAsync(Command("dotnet test"), Token);

        Assert.Equal(ApprovalAnswer.AllowOnce, answer);
        Assert.Contains("Werkbank fragt: Befehl in der Sandbox ausführen", console.Output, StringComparison.Ordinal);
        Assert.Contains("Befehl: dotnet test", console.Output, StringComparison.Ordinal);
        Assert.Contains("→ Einmal erlauben", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_second_choice_allows_for_the_session()
    {
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal(ApprovalAnswer.AllowForSession, await Prompt.AskAsync(Command("npm test"), Token));
    }

    [Fact]
    public async Task Deny_without_a_reason()
    {
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal(ApprovalAnswer.Deny(), await Prompt.AskAsync(Command("rm -rf build"), Token));
    }

    [Fact]
    public async Task Deny_with_a_reason_for_the_model()
    {
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("Bitte zuerst die Tests lesen");

        var answer = await Prompt.AskAsync(Command("rm -rf build"), Token);

        Assert.Equal(ApprovalAnswer.Deny("Bitte zuerst die Tests lesen"), answer);
    }

    [Fact]
    public async Task An_edit_shows_old_and_new_text()
    {
        console.Input.PushKey(ConsoleKey.Enter);
        var call = Call("edit_file", """{"path":"src/App.cs","old_text":"return 1;","new_text":"return 2;\n// [red]x[/]"}""");

        await Prompt.AskAsync(new ApprovalRequest(call, ToolKind.Edit, "src/App.cs"), Token);

        Assert.Contains("Werkbank fragt: Datei ändern", console.Output, StringComparison.Ordinal);
        Assert.Contains("Ziel:  src/App.cs", console.Output, StringComparison.Ordinal);
        Assert.Contains("- return 1;", console.Output, StringComparison.Ordinal);
        Assert.Contains("+ return 2;", console.Output, StringComparison.Ordinal);
        Assert.Contains("+ // [red]x[/]", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_edit_preview_reads_the_fields_of_the_real_tool_schema()
    {
        console.Input.PushKey(ConsoleKey.Enter);
        var root = Directory.CreateTempSubdirectory("werkbank-approval-");
        try
        {
            var schema = new EditFileTool(new PathGuard(root.FullName), new ReadTracker()).Definition.InputSchema;
            var required = schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()!).ToList();
            var input = required.ToDictionary(name => name, name => name == "path" ? "src/App.cs" : name.ToUpperInvariant());
            var call = new ToolUseBlock("toolu_1", "edit_file", JsonSerializer.SerializeToElement(input));

            await Prompt.AskAsync(new ApprovalRequest(call, ToolKind.Edit, "src/App.cs"), Token);

            Assert.Contains("- OLD_TEXT", console.Output, StringComparison.Ordinal);
            Assert.Contains("+ NEW_TEXT", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_write_shows_size_and_the_start_of_the_content()
    {
        console.Input.PushKey(ConsoleKey.Enter);
        var content = string.Concat(Enumerable.Range(1, 40).Select(number => $"zeile {number}\n"));
        var call = new ToolUseBlock("toolu_1", "write_file", JsonSerializer.SerializeToElement(new { path = "notes.txt", content }));

        await Prompt.AskAsync(new ApprovalRequest(call, ToolKind.Edit, "notes.txt"), Token);

        Assert.Contains($"Inhalt: 40 Zeilen, {content.Length} Zeichen", console.Output, StringComparison.Ordinal);
        Assert.Contains("zeile 30", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("zeile 31", console.Output, StringComparison.Ordinal);
        Assert.Contains("… 11 weitere Zeilen", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_with_escape_sequences_is_shown_cleaned()
    {
        console.EmitAnsiSequences();
        console.Input.PushKey(ConsoleKey.Enter);

        await Prompt.AskAsync(Command("echo \e]52;c;eA==\a"), Token);

        Assert.Contains("echo ␛]52;c;eA==␇", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("\e]52", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ctrl_c_while_asking_cancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Prompt.AskAsync(Command("ls"), cancelled.Token));
    }

    private static ApprovalRequest Command(string command) =>
        new(new ToolUseBlock("toolu_1", "run_command", JsonSerializer.SerializeToElement(new { command })), ToolKind.Command, command);

    private static ToolUseBlock Call(string name, string input) => new("toolu_1", name, JsonDocument.Parse(input).RootElement.Clone());
}
