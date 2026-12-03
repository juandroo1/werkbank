using System.CommandLine;

using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;

namespace Werkbank.Cli;

public static class ExitCodes
{
    public const int Ok = 0;
    public const int Error = 1;
}

/// <summary>Command tree of <c>werkbank</c>. So far only <c>doctor</c>; sessions follow from phase 1.</summary>
public static class WerkbankCli
{
    /// <param name="args">Command-line arguments.</param>
    /// <param name="output">Receives the command result.</param>
    /// <param name="error">Receives usage errors.</param>
    /// <param name="configuration">Settings of plan.md, section 9; tests pass their own.</param>
    /// <param name="runner">Starts docker and claude on the host; tests pass a fake.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        ConfigurationResult configuration,
        IProcessRunner runner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);

        var root = new RootCommand(
            "Werkbank: ein Coding-Agent für das Terminal mit Docker-Sandbox, Berechtigungen und Kontextverwaltung.");
        root.SetAction(async (_, _) =>
        {
            await output.WriteLineAsync("Noch keine Session-Befehle (siehe specs/001-werkbank/tasks.md). Umgebung prüfen mit: werkbank doctor");
            return ExitCodes.Ok;
        });

        var doctor = new Command(
            "doctor",
            "Prüft Konfiguration, Docker, die Sandbox-Images und ob das konfigurierte Backend bereit ist (ohne Modellaufruf).");
        doctor.SetAction((_, token) => new DoctorCommand(configuration, runner).RunAsync(output, token));
        root.Subcommands.Add(doctor);

        var parseResult = root.Parse(args);
        if (parseResult.Errors.Count > 0)
        {
            foreach (var parseError in parseResult.Errors)
            {
                await error.WriteLineAsync(parseError.Message);
            }

            await error.WriteLineAsync("Hilfe mit --help.");
            return ExitCodes.Error;
        }

        return await parseResult.InvokeAsync(new InvocationConfiguration { Output = output, Error = error }, cancellationToken);
    }
}
