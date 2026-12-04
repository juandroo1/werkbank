using System.Text;

using Spectre.Console;

using Werkbank.Cli;
using Werkbank.Cli.Terminal;
using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

Console.OutputEncoding = Encoding.UTF8;

var interrupts = new Interrupts();
using var command = interrupts.Begin();
Console.CancelKeyPress += (_, eventArgs) =>
{
    // Ctrl+C stops the current step (spec AK-7.5); the scope of the whole command is the last one to go.
    eventArgs.Cancel = interrupts.Interrupt();
};

return await WerkbankCli.RunAsync(
    args,
    new CliContext
    {
        Output = Console.Out,
        Error = Console.Error,
        Console = AnsiConsole.Console,
        Configuration = WerkbankConfiguration.FromProcess(),
        Runner = new ProcessRunner(),
        Sessions = SessionStore.ForUser(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
        Interrupts = interrupts,
    },
    command.Token);
