using System.CommandLine;

using Spectre.Console;

using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

namespace Werkbank.Cli;

public static class ExitCodes
{
    public const int Ok = 0;
    public const int Error = 1;
}

/// <summary>Command tree of <c>werkbank</c>: the interactive session, <c>resume</c>, <c>doctor</c> and <c>record</c>.</summary>
public static class WerkbankCli
{
    /// <param name="args">Command-line arguments.</param>
    /// <param name="output">Receives the command result.</param>
    /// <param name="error">Receives usage errors.</param>
    /// <param name="configuration">Settings of plan.md, section 9; tests pass their own.</param>
    /// <param name="runner">Starts docker and claude on the host; tests pass a fake.</param>
    /// <param name="sessions">Where transcripts are stored; tests pass a temporary directory.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    public static Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        ConfigurationResult configuration,
        IProcessRunner runner,
        SessionStore sessions,
        CancellationToken cancellationToken = default) =>
        RunAsync(
            args,
            new CliContext
            {
                Output = output,
                Error = error,
                Console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(output) }),
                Configuration = configuration,
                Runner = runner,
                Sessions = sessions,
            },
            cancellationToken);

    public static async Task<int> RunAsync(string[] args, CliContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (output, error, configuration, runner, sessions) = (context.Output, context.Error, context.Configuration, context.Runner, context.Sessions);

        var root = new RootCommand(
            "Werkbank: ein Coding-Agent für das Terminal mit Docker-Sandbox, Berechtigungen und Kontextverwaltung.");
        var workspace = new Option<string?>("--workspace", "-w") { Description = "Ordner des Git-Repos, an dem Werkbank arbeitet; am besten eine Kopie." };
        var allowNetwork = new Option<bool>("--allow-network") { Description = "Netzwerk in der Sandbox erlauben (z. B. für dotnet restore). Standard: aus." };
        root.Options.Add(workspace);
        root.Options.Add(allowNetwork);
        root.SetAction(async (result, token) =>
        {
            if (result.GetValue(workspace) is not { Length: > 0 } path)
            {
                await error.WriteLineAsync("Workspace angeben: werkbank --workspace <pfad>. Umgebung prüfen mit: werkbank doctor");
                return ExitCodes.Error;
            }

            return await WithSettingsAsync(context, settings =>
                new InteractiveSession(context, settings).StartAsync(path, result.GetValue(allowNetwork), token));
        });

        var resumeId = new Argument<string>("session-id") { Description = "ID der Session, z. B. 20261203-142501-a1b2c3." };
        var resume = new Command("resume", "Setzt eine Session fort: gleicher System-Prompt und Verlauf, neue Sandbox.") { resumeId };
        resume.SetAction((result, token) => WithSettingsAsync(context, settings =>
            new InteractiveSession(context, settings).ResumeAsync(result.GetRequiredValue(resumeId), token)));
        root.Subcommands.Add(resume);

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

    private static async Task<int> WithSettingsAsync(CliContext context, Func<WerkbankSettings, Task<int>> session)
    {
        if (context.Configuration.Settings is not { } settings)
        {
            foreach (var problem in context.Configuration.Errors)
            {
                await context.Error.WriteLineAsync(problem);
            }

            await context.Error.WriteLineAsync("Die Konfiguration ist ungültig; Details mit werkbank doctor.");
            return ExitCodes.Error;
        }

        return await session(settings);
    }
}
