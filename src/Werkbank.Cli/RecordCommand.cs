using Werkbank.Core.Sessions;

namespace Werkbank.Cli;

/// <summary><c>werkbank record &lt;session-id&gt;</c>: replay file from the transcript of a session (spec AK-8.2).</summary>
public sealed class RecordCommand(SessionStore sessions)
{
    public async Task<int> RunAsync(string sessionId, string? output, bool force, TextWriter console, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(error);

        try
        {
            var script = sessions.Record(sessionId);
            var path = Path.GetFullPath(output ?? $"{sessionId}.replay.json");
            if (File.Exists(path) && !force)
            {
                await error.WriteLineAsync($"{path} existiert bereits. Überschreiben mit --force.");
                return ExitCodes.Error;
            }

            await File.WriteAllTextAsync(path, script.ToJson(indented: true) + "\n", cancellationToken);
            await console.WriteLineAsync($"Replay mit {script.Responses.Count} Antworten geschrieben: {path}");
            await console.WriteLineAsync("Vor dem Commit auf persönliche Daten prüfen (lokale Pfade, Inhalte eigener Repos).");
            return ExitCodes.Ok;
        }
        catch (SessionException exception)
        {
            await error.WriteLineAsync(exception.Message);
            return ExitCodes.Error;
        }
    }
}
