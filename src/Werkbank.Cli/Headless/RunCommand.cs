using System.Globalization;
using System.Text;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Permissions;

namespace Werkbank.Cli.Headless;

/// <summary>What <c>werkbank run</c> is asked to do.</summary>
/// <param name="Mode">Null for <c>WERKBANK_DEFAULT_MODE</c>.</param>
public sealed record RunRequest(
    string Task,
    string Workspace,
    PermissionMode? Mode = null,
    int MaxTurns = RunRequest.DefaultMaxTurns,
    decimal? MaxCostUsd = null,
    bool AllowNetwork = false,
    bool Json = false)
{
    public const int DefaultMaxTurns = 50;
}

/// <summary>
/// <c>werkbank run</c> (spec AK-7.1 to AK-7.3): one task without a person. What would need approval is denied, as the
/// mode says. Progress goes to stderr, the result to stdout, as text or JSON; the exit code tells success, abort,
/// refusal and error apart. The session is stored like any other and can be resumed.
/// </summary>
public sealed class RunCommand(CliContext context)
{
    public async Task<int> RunAsync(RunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var progress = new HeadlessProgress(context.Error);
        if (context.Configuration.Settings is not { } settings)
        {
            return await FailAsync(request, null, string.Join(" ", context.Configuration.Errors), progress);
        }

        var mode = request.Mode ?? SessionRuntime.DefaultMode(settings);
        var place = new SessionPlace(Core.Sessions.SessionId.New(context.Time), request.Workspace, request.AllowNetwork);
        SessionRuntime runtime;
        try
        {
            runtime = await SessionRuntime.StartAsync(context, settings, place, progress: progress.Write, cancellationToken: cancellationToken);
        }
        catch (SessionStartException exception)
        {
            return await FailAsync(request with { Mode = mode }, settings, exception.Message, progress);
        }
        catch (OperationCanceledException)
        {
            return await FailAsync(request with { Mode = mode }, settings, "Abgebrochen, bevor die Session begann.", progress, AgentRunStatus.Cancelled);
        }

        await using (runtime)
        {
            var baseCommit = await runtime.BaseCommitAsync(CancellationToken.None);
            var conversation = runtime.NewConversation(mode, prompt: null, request.MaxTurns, request.MaxCostUsd, place.SessionId);
            using (conversation.Writer)
            {
                // The first Ctrl+C stops the run (spec AK-7.5); the result, the diff and the cleanup still follow.
                AgentRunResult result;
                using (var run = context.Interrupts.Begin(cancellationToken))
                {
                    result = await conversation.Loop.RunAsync(request.Task, progress, run.Token);
                }

                var output = new RunResult
                {
                    Status = RunResult.StatusName(result.Status),
                    ExitCode = RunResult.ExitCodeOf(result.Status),
                    SessionId = conversation.SessionId,
                    Mode = mode.Name(),
                    Model = settings.Model,
                    Summary = result.FinalText,
                    Truncated = result.Truncated,
                    Error = result.Error,
                    Refusal = result.Status == AgentRunStatus.Refused ? new RunRefusal(result.StopDetails?.Category, result.StopDetails?.Explanation) : null,
                    Metrics = Metrics(result),
                };

                if (request.Json)
                {
                    try
                    {
                        var diff = await runtime.DiffAsync(baseCommit, CancellationToken.None);
                        output = output with { Diff = diff.Text, DiffTruncated = diff.Truncated };
                    }
                    catch (SessionStartException exception)
                    {
                        progress.Write("Der Diff liess sich nicht ermitteln: " + exception.Message);
                    }

                    await context.Output.WriteLineAsync(output.ToJson());
                }
                else
                {
                    await context.Output.WriteAsync(await TextAsync(output, runtime, baseCommit, progress));
                }

                return output.ExitCode;
            }
        }
    }

    private async Task<int> FailAsync(RunRequest request, WerkbankSettings? settings, string message, HeadlessProgress progress, AgentRunStatus status = AgentRunStatus.Error)
    {
        progress.Write(message);
        var output = new RunResult
        {
            Status = RunResult.StatusName(status),
            ExitCode = RunResult.ExitCodeOf(status),
            Mode = (request.Mode ?? (settings is null ? PermissionMode.Default : SessionRuntime.DefaultMode(settings))).Name(),
            Model = settings?.Model,
            Error = message,
        };
        if (request.Json)
        {
            await context.Output.WriteLineAsync(output.ToJson());
        }

        return output.ExitCode;
    }

    private static RunMetrics Metrics(AgentRunResult result) => new()
    {
        Turns = result.Turns,
        ToolCalls = result.ToolCalls,
        InputTokens = result.Usage.InputTokens,
        OutputTokens = result.Usage.OutputTokens,
        CacheReadInputTokens = result.Usage.CacheReadInputTokens,
        CacheCreationInputTokens = result.Usage.CacheCreationInputTokens,
        CostUsd = result.CostUsd,
        CostIsEstimate = result.CostIsEstimate,
        DurationMs = (long)result.Duration.TotalMilliseconds,
        Compactions = result.Compactions,
    };

    /// <summary>The result for a person: answer, status, figures, changes, how to resume. Cleaned like the terminal UI.</summary>
    private static async Task<string> TextAsync(RunResult output, SessionRuntime runtime, string baseCommit, HeadlessProgress progress)
    {
        var text = new StringBuilder();
        if (output.Summary.Trim().Length > 0)
        {
            text.Append(TerminalText.Clean(output.Summary.Trim())).Append("\n\n");
        }

        text.Append("Status: ").Append(TerminalText.Clean(StatusText(output))).Append('\n');
        if (output.Refusal?.Explanation is { Length: > 0 } explanation)
        {
            text.Append(TerminalText.Clean(explanation)).Append('\n');
        }

        var metrics = output.Metrics!;
        text.Append(CultureInfo.InvariantCulture, $"{metrics.Turns} Anfragen · {metrics.ToolCalls} Tool-Aufrufe · {SessionView.Number(metrics.TotalTokens)} Tokens · ")
            .Append(SessionView.Cost(metrics.CostUsd, metrics.CostIsEstimate))
            .Append(CultureInfo.InvariantCulture, $" · {metrics.DurationMs / 1000.0:0.0} s");
        if (metrics.Compactions > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $" · {metrics.Compactions} Kompaktierungen");
        }

        text.Append('\n');
        try
        {
            var changes = await runtime.ChangesAsync(baseCommit, CancellationToken.None);
            if (changes.Stat.Length > 0)
            {
                text.Append("Geänderte Dateien:\n").Append(TerminalText.Clean(changes.Stat)).Append('\n');
            }

            if (changes.NewFiles.Count > 0)
            {
                text.Append("Neue Dateien:\n");
                foreach (var file in changes.NewFiles)
                {
                    text.Append(' ').Append(TerminalText.Clean(file)).Append('\n');
                }
            }
        }
        catch (SessionStartException exception)
        {
            progress.Write("Die Änderungen liessen sich nicht ermitteln: " + exception.Message);
        }

        return text.Append("Fortsetzen mit: werkbank resume ").Append(output.SessionId).Append('\n').ToString();
    }

    private static string StatusText(RunResult output) => output.Status switch
    {
        "completed" => output.Truncated ? "erfolgreich, die Antwort wurde bei max_tokens abgeschnitten" : "erfolgreich",
        "max_turns" => "Abbruch, die Grenze max_turns ist erreicht",
        "budget" => "Abbruch, das Kostenbudget ist aufgebraucht",
        "context_limit" => "Abbruch wegen Kontext: " + output.Error,
        "cancelled" => "abgebrochen",
        "refused" => "vom Modell abgelehnt" + (output.Refusal?.Category is { } category ? $" (Kategorie {category})" : ""),
        _ => "Fehler: " + output.Error,
    };
}
