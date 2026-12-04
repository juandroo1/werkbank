using System.Text;

using Spectre.Console;

namespace Werkbank.Cli.Terminal;

/// <summary>Reads one line of input: printable characters, backspace, enter; Ctrl+D or Ctrl+Z on an empty line ends.</summary>
public static class TerminalInput
{
    /// <returns>The line, or null at the end of the input.</returns>
    /// <exception cref="OperationCanceledException">Ctrl+C while reading.</exception>
    public static async Task<string?> ReadLineAsync(IAnsiConsole console, string promptMarkup, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(console);

        console.Markup(promptMarkup);
        var line = new StringBuilder();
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
                console.WriteLine();
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (read is not { } key)
            {
                console.WriteLine();
                return null;
            }

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    console.WriteLine();
                    return line.ToString();
                case ConsoleKey.Backspace:
                    if (line.Length > 0)
                    {
                        line.Length--;
                        console.Cursor.Move(CursorDirection.Left, 1);
                        console.Write(" ");
                        console.Cursor.Move(CursorDirection.Left, 1);
                    }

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
                    }

                    break;
            }
        }
    }
}
