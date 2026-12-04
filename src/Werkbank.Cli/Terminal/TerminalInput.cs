using System.Globalization;
using System.Text;

using Spectre.Console;

namespace Werkbank.Cli.Terminal;

/// <summary>
/// Reads one line of input: printable characters, backspace, enter; Ctrl+D or Ctrl+Z on an empty line ends. With slash
/// commands, a line that starts with <c>/</c> shows the matching commands below it (spec AK-1.6): up and down mark one,
/// Tab takes the marked one, Enter sends the line as typed.
/// </summary>
public static class TerminalInput
{
    /// <param name="commands">Commands to suggest; null for none.</param>
    /// <returns>The line, or null at the end of the input.</returns>
    /// <exception cref="OperationCanceledException">Ctrl+C while reading.</exception>
    public static async Task<string?> ReadLineAsync(
        IAnsiConsole console,
        string promptMarkup,
        CancellationToken cancellationToken,
        IReadOnlyList<SlashCommand>? commands = null)
    {
        ArgumentNullException.ThrowIfNull(console);

        console.Markup(promptMarkup);
        var line = new StringBuilder();
        var suggestions = new Suggestions(console, Markup.Remove(promptMarkup).Length, commands);
        try
        {
            while (true)
            {
                ConsoleKeyInfo? read;
                try
                {
                    read = await console.Input.ReadKeyAsync(intercept: true, cancellationToken);
                }
                catch (InvalidOperationException)
                {
                    // No input available: redirected or, in tests, used up.
                    suggestions.Clear();
                    console.WriteLine();
                    return null;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (read is not { } key)
                {
                    suggestions.Clear();
                    console.WriteLine();
                    return null;
                }

                switch (key.Key)
                {
                    case ConsoleKey.Enter:
                        suggestions.Clear();
                        console.WriteLine();
                        return line.ToString();
                    case ConsoleKey.Backspace:
                        if (line.Length > 0)
                        {
                            line.Length--;
                            console.Cursor.Move(CursorDirection.Left, 1);
                            console.Write(" ");
                            console.Cursor.Move(CursorDirection.Left, 1);
                            suggestions.Update(line.ToString());
                        }

                        break;
                    case ConsoleKey.Tab:
                        if (suggestions.Marked is { } marked)
                        {
                            var completed = marked.Name + (marked.Argument is null ? "" : " ");
                            var rest = completed[line.Length..];
                            line.Append(rest);
                            console.Write(new Text(rest));
                            suggestions.Update(line.ToString());
                        }

                        break;
                    case ConsoleKey.UpArrow:
                        suggestions.Move(-1);
                        break;
                    case ConsoleKey.DownArrow:
                        suggestions.Move(1);
                        break;
                    default:
                        if (line.Length == 0 && key.KeyChar is '\x04' or '\x1a')
                        {
                            console.WriteLine();
                            return null;
                        }

                        if (!char.IsControl(key.KeyChar) && key.KeyChar != '\0')
                        {
                            line.Append(key.KeyChar);
                            console.Write(new Text(TerminalText.Clean(key.KeyChar.ToString())));
                            suggestions.Update(line.ToString());
                        }

                        break;
                }
            }
        }
        finally
        {
            // Ctrl+C leaves no suggestions behind.
            suggestions.Clear();
        }
    }

    /// <summary>
    /// The suggestions below the input line. They are drawn after the cursor, which then moves back relatively, so
    /// they work at the bottom of the screen too, where the terminal scrolls. Only with ANSI.
    /// </summary>
    private sealed class Suggestions(IAnsiConsole console, int promptWidth, IReadOnlyList<SlashCommand>? commands)
    {
        private static readonly Style Normal = new(decoration: Decoration.Dim);
        private static readonly Style Highlight = new(Color.Black, Color.Aqua);

        private readonly bool enabled = commands is not null && console.Profile.Capabilities.Ansi;
        private IReadOnlyList<SlashCommand> shown = [];
        private int marked;
        private int column;

        public SlashCommand? Marked => shown.Count == 0 ? null : shown[marked];

        public void Update(string line)
        {
            if (!enabled)
            {
                return;
            }

            var next = SlashCommands.Matching(commands!, line);
            column = promptWidth + line.Length;
            if (next.Count == 0 && shown.Count == 0)
            {
                return;
            }

            shown = next;
            marked = 0;
            Draw();
        }

        public void Move(int step)
        {
            if (shown.Count == 0)
            {
                return;
            }

            marked = (marked + step + shown.Count) % shown.Count;
            Draw();
        }

        public void Clear()
        {
            if (shown.Count == 0)
            {
                return;
            }

            shown = [];
            console.WriteAnsi("\e[J");
        }

        private void Draw()
        {
            console.WriteAnsi("\e[J");
            if (shown.Count == 0)
            {
                return;
            }

            var nameWidth = shown.Max(command => command.Name.Length);
            for (var index = 0; index < shown.Count; index++)
            {
                var command = shown[index];
                var text = $"  {command.Name.PadRight(nameWidth)}   {command.Description}";
                if (text.Length >= console.Profile.Width)
                {
                    // A wrapped line would break the relative way back.
                    text = text[..Math.Max(0, console.Profile.Width - 2)] + "…";
                }

                console.WriteAnsi("\r\n");
                console.Write(new Text(text, index == marked ? Highlight : Normal));
            }

            console.WriteAnsi(string.Create(CultureInfo.InvariantCulture, $"\e[{shown.Count}A\r\e[{column}C"));
        }
    }
}
