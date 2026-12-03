using System.CommandLine;

using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

namespace Werkbank.Cli;

public static class ExitCodes
{
    public const int Ok = 0;
    public const int Error = 1;
}

/// <summary>Command tree of <c>werkbank</c>. So far <c>doctor</c> and <c>record</c>; sessions follow in phase 3.</summary>
public static class WerkbankCli
{
    /// <param name="args">Command-line arguments.</param>
    /// <param name="output">Receives the command result.</param>
    /// <param name="error">Receives usage errors.</param>
    /// <param name="configuration">Settings of plan.md, section 9; tests pass their own.</param>
    /// <param name="runner">Starts docker and claude on the host; tests pass a fake.</param>
    /// <param name="sessions">Where transcripts are stored; tests pass a temporary directory.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        ConfigurationResult configuration,
        IProcessRunner runner,
        SessionStore sessions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);

        var root = new RootCommand(
            "Werkbank: ein Coding-Agent für das Terminal mit Docker-Sandbox, Berechtigungen und Kontextverwaltung.");
        root.SetAction(async (_, _) =>
        {
            await output.WriteLineAsync("Noch keine interaktive Session (siehe specs/001-werkbank/tasks.md). Umgebung prüfen mit: werkbank doctor");
            return ExitCodes.Ok;
        });

        var doctor = new Command(
            "doctor",
            "Prüft Konfiguration, Docker, die Sandbox-Images und ob das konfigurierte Backend bereit ist (ohne Modellaufruf).");
        doctor.SetAction((_, token) => new DoctorCommand(configuration, runner).RunAsync(output, token));
        root.Subcommands.Add(doctor);

        var sessionId = new Argument<string>("session-id") { Description = "ID der Session, z. B. 20261203-142501-a1b2c3." };
        var outputFile = new Option<string?>("--output", "-o") { Description = "Ziel der Replay-Datei (Standard: <session-id>.replay.json im aktuellen Ordner)." };
        var force = new Option<bool>("--force") { Description = "Bestehende Datei überschreiben." };
        var record = new Command("record", "Erzeugt aus dem Transkript einer Session eine Replay-Datei für Tests.")
        {
            sessionId,
            outputFile,
            force,
        };
        record.SetAction((result, token) => new RecordCommand(sessions).RunAsync(
            result.GetRequiredValue(sessionId), result.GetValue(outputFile), result.GetValue(force), output, error, token));
        root.Subcommands.Add(record);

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
