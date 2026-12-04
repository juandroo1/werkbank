using Spectre.Console.Testing;

using Werkbank.Cli.Terminal;

namespace Werkbank.Cli.Tests.Terminal;

public sealed class TerminalInputTests
{
    private readonly TestConsole console = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_a_line_with_backspace()
    {
        console.Input.PushText("hallx");
        console.Input.PushKey(ConsoleKey.Backspace);
        console.Input.PushTextWithEnter("o");

        Assert.Equal("hallo", await TerminalInput.ReadLineAsync(console, "› ", Token));
    }

    [Theory]
    [InlineData('\x04', ConsoleKey.D)]
    [InlineData('\x1a', ConsoleKey.Z)]
    public async Task Ctrl_d_or_ctrl_z_on_an_empty_line_ends_the_input(char character, ConsoleKey key)
    {
        console.Input.PushKey(new ConsoleKeyInfo(character, key, shift: false, alt: false, control: true));

        Assert.Null(await TerminalInput.ReadLineAsync(console, "› ", Token));
    }

    [Fact]
    public async Task Control_characters_are_not_taken_into_the_line()
    {
        console.Input.PushKey(new ConsoleKeyInfo('\e', ConsoleKey.Escape, false, false, false));
        console.Input.PushTextWithEnter("a");

        Assert.Equal("a", await TerminalInput.ReadLineAsync(console, "› ", Token));
    }

    [Fact]
    public async Task The_end_of_the_input_ends_the_session()
    {
        Assert.Null(await TerminalInput.ReadLineAsync(console, "› ", Token));
    }

    [Fact]
    public async Task Ctrl_c_while_reading_cancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        console.Input.PushTextWithEnter("x");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TerminalInput.ReadLineAsync(console, "› ", cancelled.Token));
    }
}
