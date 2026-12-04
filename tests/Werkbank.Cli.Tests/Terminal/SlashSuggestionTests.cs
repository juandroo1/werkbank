using Spectre.Console.Testing;

using Werkbank.Cli.Terminal;

namespace Werkbank.Cli.Tests.Terminal;

/// <summary>Suggestions for slash commands while typing (spec AK-1.6).</summary>
public sealed class SlashSuggestionTests : IDisposable
{
    private const string Prompt = "› ";

    private readonly TestConsole console = new();

    public SlashSuggestionTests()
    {
        console.EmitAnsiSequences();
        console.Width(80);
    }

    public void Dispose() => console.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Matching_commands_start_with_the_line_and_are_sorted()
    {
        Assert.Equal(["/compact", "/cost"], Names(SlashCommands.Matching(SlashCommands.All, "/co")));
        Assert.Equal(SlashCommands.All.Select(command => command.Name).Order(StringComparer.Ordinal), Names(SlashCommands.Matching(SlashCommands.All, "/")));
        Assert.Empty(SlashCommands.Matching(SlashCommands.All, "/mode "));
        Assert.Empty(SlashCommands.Matching(SlashCommands.All, "/x"));
        Assert.Empty(SlashCommands.Matching(SlashCommands.All, "co"));
        Assert.Empty(SlashCommands.Matching(SlashCommands.All, ""));
    }

    [Fact]
    public async Task A_slash_shows_every_command_with_its_description_below_the_line()
    {
        console.Input.PushText("/");
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/", await Read());
        foreach (var command in SlashCommands.All)
        {
            Assert.Contains(command.Name, console.Output, StringComparison.Ordinal);
            Assert.Contains(command.Description, console.Output, StringComparison.Ordinal);
        }

        // Drawn below the line, then back up by seven lines to the end of the input (prompt and "/": column 3).
        Assert.Contains("\e[7A\r\e[3C", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tab_takes_the_marked_suggestion()
    {
        console.Input.PushText("/co");
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/compact", await Read());
        Assert.Contains("\e[2A\r\e[5C", console.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.UpArrow)]
    public async Task The_arrows_move_the_mark(ConsoleKey arrow)
    {
        console.Input.PushText("/co");
        console.Input.PushKey(arrow);
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/cost", await Read());
    }

    [Fact]
    public async Task A_command_with_an_argument_gets_a_space()
    {
        console.Input.PushText("/mo");
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushTextWithEnter("plan");

        Assert.Equal("/mode plan", await Read());
    }

    [Fact]
    public async Task Enter_sends_the_line_as_typed_and_removes_the_suggestions()
    {
        console.Input.PushText("/co");
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/co", await Read());
        Assert.EndsWith("\e[J" + Environment.NewLine, console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Backspace_brings_the_suggestions_back()
    {
        console.Input.PushText("/cox");
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushKey(ConsoleKey.Backspace);
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/compact", await Read());
    }

    [Theory]
    [InlineData("hallo /co")]
    [InlineData("/mode p")]
    [InlineData("/x")]
    public async Task Without_matching_commands_there_are_no_suggestions_and_tab_does_nothing(string text)
    {
        console.Input.PushText(text);
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal(text, await Read());
        Assert.DoesNotContain("Berechtigungsmodus", LastFrame(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_space_after_the_command_removes_the_suggestions()
    {
        console.Input.PushText("/mode");
        console.Input.PushText(" ");
        console.Input.PushKey(ConsoleKey.Tab);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/mode ", await Read());
        Assert.DoesNotContain("Berechtigungsmodus", LastFrame(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_ansi_there_are_no_suggestions_but_the_input_works()
    {
        using var plain = new TestConsole();
        plain.Profile.Capabilities.Ansi = false;
        plain.Input.PushText("/co");
        plain.Input.PushKey(ConsoleKey.Tab);
        plain.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("/co", await TerminalInput.ReadLineAsync(plain, Prompt, Token, SlashCommands.All));
        Assert.DoesNotContain('\e', plain.Output);
        Assert.DoesNotContain("/compact", plain.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_long_description_is_cut_so_the_line_does_not_wrap()
    {
        console.Width(30);
        console.Input.PushText("/comp");
        console.Input.PushKey(ConsoleKey.Enter);

        await Read();

        Assert.Contains("  /compact   Verlauf jetzt d…", console.Output, StringComparison.Ordinal);
    }

    /// <summary>What was drawn after the suggestions were last cleared.</summary>
    private string LastFrame()
    {
        var index = console.Output.LastIndexOf("\e[J", StringComparison.Ordinal);
        return index < 0 ? console.Output : console.Output[index..];
    }

    private Task<string?> Read() => TerminalInput.ReadLineAsync(console, Prompt, Token, SlashCommands.All);

    private static IEnumerable<string> Names(IEnumerable<SlashCommand> commands) => commands.Select(command => command.Name);
}
