using Spectre.Console;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Sessions;
using Werkbank.Permissions;

namespace Werkbank.Cli;

/// <summary>
/// The interactive session (spec US-1, AK-7.4, AK-7.5): checks the workspace, starts the sandbox, then reads inputs
/// and slash commands until <c>/exit</c> or the end of the input, and shows at the end what changed in the workspace.
/// Git runs only in the sandbox; nothing is committed.
/// </summary>
public sealed class InteractiveSession
{
    public const string NotAGitRepo = SessionRuntime.NotAGitRepo;

    public const string NetworkQuestion =
        "Netzwerk in der Sandbox erlauben? Befehle des Modells können dann Daten laden und senden, auch Inhalte des Workspace. Nötig z. B. für npm ci oder dotnet restore.";

    private static readonly Style Dim = new(decoration: Decoration.Dim);

    private readonly CliContext context;
    private readonly WerkbankSettings settings;
    private readonly IAnsiConsole console;
    private readonly SessionView view;
    private readonly TerminalApprovalPrompt approval;

    private SessionRuntime? runtime;
    private PermissionMode mode;
    private SessionConversation? active;

    public InteractiveSession(CliContext context, WerkbankSettings settings)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);

        this.context = context;
        this.settings = settings;
        console = context.Console;
        view = new SessionView(console, context.Time);
        approval = new TerminalApprovalPrompt(console, view);
        mode = SessionRuntime.DefaultMode(settings);
    }

    /// <summary>The ID of the current session; changes with <c>/clear</c>.</summary>
    public string? SessionId => active?.SessionId;

    /// <summary><c>werkbank --workspace &lt;pfad&gt;</c>.</summary>
    public async Task<int> StartAsync(string workspace, bool network, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspace);

        var root = Path.GetFullPath(workspace);
        try
        {
            if (!console.Profile.Capabilities.Interactive)
            {
                Error("Die interaktive Session braucht ein Terminal.");
                return ExitCodes.Error;
            }

            if (!network)
            {
                // The workspace first: nobody answers a question that an error message follows.
                SessionRuntime.CheckWorkspace(root);
                if (await AskNetworkAsync(cancellationToken) is not { } allowed)
                {
                    Error("Abgebrochen.");
                    return ExitCodes.Error;
                }

                network = allowed;
            }

            var place = new SessionPlace(Core.Sessions.SessionId.New(context.Time), root, network);
            if (!await OpenAsync(place, cancellationToken))
            {
                return ExitCodes.Error;
            }

            active = runtime!.NewConversation(mode, approval, AgentOptionsDefaults.MaxTurns, maxCostUsd: null, place.SessionId);
            Banner(root, runtime.PromptWarnings, resumedMessages: null);
            await LoopAsync(cancellationToken);
            return ExitCodes.Ok;
        }
        catch (SessionStartException exception)
        {
            Error(exception.Message);
            return ExitCodes.Error;
        }
        finally
        {
            await CloseAsync();
        }
    }

    /// <summary><c>werkbank resume &lt;session-id&gt;</c>: same system prompt, network and image, a new container (spec AK-7.4).</summary>
    public async Task<int> ResumeAsync(string sessionId, CancellationToken cancellationToken)
    {
        Transcript saved;
        TranscriptWriter writer;
        try
        {
            (saved, writer) = context.Sessions.OpenForResume(sessionId, context.Time);
        }
        catch (SessionException exception)
        {
            Error(exception.Message);
            return ExitCodes.Error;
        }

        try
        {
            var header = saved.Header;
            if (!await OpenAsync(new SessionPlace(sessionId, header.Workspace, header.NetworkAllowed, header.SandboxImage, header.SystemPrompt, DisabledOf(header)), cancellationToken))
            {
                return ExitCodes.Error;
            }

            active = runtime!.Resume(saved, writer, mode, approval, AgentOptionsDefaults.MaxTurns, maxCostUsd: null);
            Banner(header.Workspace, [], resumedMessages: saved.Messages.Count);
            await LoopAsync(cancellationToken);
            return ExitCodes.Ok;
        }
        catch (SessionStartException exception)
        {
            Error(exception.Message);
            return ExitCodes.Error;
        }
        finally
        {
            if (active is null)
            {
                writer.Dispose();
            }

            await CloseAsync();
        }
    }

    /// <summary>
    /// Network in the sandbox only after a clear yes (spec AK-3.3); Enter means no. Null if the question was cancelled
    /// or the input ended.
    /// </summary>
    private async Task<bool?> AskNetworkAsync(CancellationToken cancellationToken)
    {
        var question = new ConfirmationPrompt(Markup.Escape(NetworkQuestion))
        {
            DefaultValue = false,
            Yes = 'j',
            No = 'n',
            InvalidChoiceMessage = "[yellow]Bitte j oder n eingeben.[/]",
        };
        using var scope = context.Interrupts.Begin(cancellationToken);
        try
        {
            return await question.ShowAsync(console, scope.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            // No input available: redirected or, in tests, used up.
            return null;
        }
    }

    /// <summary>Starts the runtime; false after an error message.</summary>
    private async Task<bool> OpenAsync(SessionPlace place, CancellationToken cancellationToken)
    {
        if (!console.Profile.Capabilities.Interactive)
        {
            Error("Die interaktive Session braucht ein Terminal.");
            return false;
        }

        runtime = await SessionRuntime.StartAsync(context, settings, place, view, view, message => Info(message), cancellationToken);
        return true;
    }

    private void Banner(string root, IReadOnlyList<string> promptWarnings, int? resumedMessages)
    {
        var session = active!;
        var current = runtime!;
        console.Write(new Rule("[bold]Werkbank[/]").LeftJustified());
        Info(resumedMessages is { } count
            ? $"Session {session.Writer.SessionId} fortgesetzt ({count} Nachrichten); die Sandbox ist neu."
            : $"Session {session.Writer.SessionId}");
        Info($"Workspace {root} · Modell {settings.Model} · Backend {WerkbankConfiguration.Name(settings.Backend)} · Sandbox {current.Image}");
        if (current.AllowNetwork)
        {
            view.Info("Netzwerk in der Sandbox ist an. Befehle des Modells können Daten senden und laden.", new Style(Color.Red, decoration: Decoration.Bold));
        }

        if (current.Rules.Files.Count > 0)
        {
            Info("Regeln: " + string.Join(", ", current.Rules.Files));
        }

        foreach (var warning in current.Rules.Warnings.Concat(promptWarnings))
        {
            view.Info("Warnung: " + warning, new Style(Color.Yellow));
        }

        Info($"Modus {mode.Name()}. Hilfe mit /help, beenden mit /exit. Ctrl+C bricht den laufenden Schritt ab.");
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line;
            using (var input = context.Interrupts.Begin(cancellationToken))
            {
                try
                {
                    line = await TerminalInput.ReadLineAsync(console, PromptMarkup(), input.Token, SlashCommands.All);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    console.WriteLine();
                    Info("Beenden mit /exit.");
                    continue;
                }
            }

            if (line is null)
            {
                return;
            }

            line = line.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('/'))
            {
                if (!await CommandAsync(line, cancellationToken))
                {
                    return;
                }

                continue;
            }

            using var run = context.Interrupts.Begin(cancellationToken);
            var result = await active!.Loop.RunAsync(line, view, run.Token);
            view.ShowResult(result);
        }
    }

    private string PromptMarkup() =>
        (runtime!.AllowNetwork ? "[red bold][[Netzwerk an]][/] " : "") + $"[dim]{Markup.Escape(mode.Name())}[/] [bold]werkbank ›[/] ";

    /// <returns>False for <c>/exit</c>.</returns>
    private async Task<bool> CommandAsync(string line, CancellationToken cancellationToken)
    {
        var parts = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var argument = parts.Length > 1 ? parts[1] : "";
        using var scope = context.Interrupts.Begin(cancellationToken);
        try
        {
            switch (parts[0])
            {
                case "/exit":
                    return false;
                case "/help":
                    Help();
                    break;
                case "/mode":
                    await ModeAsync(argument, scope.Token);
                    break;
                case "/cost":
                    Cost();
                    break;
                case "/compact":
                    await CompactAsync(scope.Token);
                    break;
                case "/clear":
                    Clear();
                    break;
                case "/todo":
                    Info(active!.Todos.Items.Count == 0 ? "Keine Todos." : active.Todos.Format());
                    break;
                default:
                    view.Info($"Unbekannter Befehl {parts[0]}. Hilfe mit /help.", new Style(Color.Yellow));
                    break;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Info("Abgebrochen.");
        }

        return true;
    }

    private void Help()
    {
        var table = new Table().NoBorder().HideHeaders().AddColumn("Befehl").AddColumn("Wirkung");
        foreach (var command in SlashCommands.All)
        {
            table.AddRow(Markup.Escape(command.Name + (command.Argument is null ? "" : " " + command.Argument)), Markup.Escape(command.Description));
        }

        console.Write(table);
    }

    private async Task ModeAsync(string argument, CancellationToken cancellationToken)
    {
        PermissionMode next;
        if (argument.Length == 0)
        {
            next = await new SelectionPrompt<PermissionMode>()
                .Title($"Modus (jetzt {Markup.Escape(mode.Name())}):")
                .AddChoices(PermissionMode.Plan, PermissionMode.Default, PermissionMode.AutoEdit, PermissionMode.Auto)
                .UseConverter(PermissionModes.Name)
                .ShowAsync(console, cancellationToken);
        }
        else if (!PermissionModes.TryParse(argument, out next))
        {
            view.Info($"Unbekannter Modus «{argument}». Erlaubt: plan, default, auto-edit, auto.", new Style(Color.Yellow));
            return;
        }

        if (active!.Loop.ChangeMode(active.Gate, next, headless: false))
        {
            mode = next;
            Info($"Modus {mode.Name()}.");
        }
        else
        {
            Info($"Der Modus ist schon {mode.Name()}.");
        }
    }

    private void Cost()
    {
        var usage = active!.Loop.Usage;
        var tokens = usage.Tokens;
        Info($"Anfragen: {usage.ModelCalls}");
        Info($"Tokens: Input {SessionView.Number(tokens.InputTokens)}, Output {SessionView.Number(tokens.OutputTokens)}, "
            + $"Cache lesen {SessionView.Number(tokens.CacheReadInputTokens)}, Cache schreiben {SessionView.Number(tokens.CacheCreationInputTokens)}");
        Info($"Kosten: {SessionView.Cost(usage.CostUsd, usage.CostIsEstimate)}{(usage.CostIsEstimate ? " (geschätzt)" : "")}");
        Info($"Kompaktierungen: {active.Loop.Compactions}");
    }

    /// <summary>The ablation tools missing from the tools of a saved session; resume needs the same tool list.</summary>
    private static HashSet<string> DisabledOf(Core.Sessions.SessionStartEvent header) =>
        [.. Core.Configuration.WerkbankConfiguration.AblationTools.Where(tool => header.Tools.All(definition => definition.Name != tool))];

    private async Task CompactAsync(CancellationToken cancellationToken)
    {
        if (settings.Compaction == CompactionMode.Server)
        {
            Info("Im Modus server kompaktiert die API selbst.");
            return;
        }

        if (active!.Loop.Conversation.Count == 0)
        {
            Info("Nichts zu kompaktieren.");
            return;
        }

        var result = await active.Loop.CompactAsync(view, cancellationToken);
        if (result.Status != AgentRunStatus.Completed)
        {
            view.ShowResult(result);
        }
    }

    private void Clear()
    {
        var previous = active!;
        previous.Writer.Dispose();
        active = runtime!.NewConversation(mode, approval, AgentOptionsDefaults.MaxTurns, maxCostUsd: null);
        Info($"Neue Session {active.Writer.SessionId}. Die bisherige lässt sich mit werkbank resume {previous.Writer.SessionId} fortsetzen.");
    }

    /// <summary>Summary of the changes (spec AK-1.4), then everything is closed.</summary>
    private async Task CloseAsync()
    {
        try
        {
            if (active is not null && runtime is not null)
            {
                await SummaryAsync(runtime, active);
            }
        }
        finally
        {
            active?.Writer.Dispose();
            if (runtime is not null)
            {
                await runtime.DisposeAsync();
            }
        }
    }

    private async Task SummaryAsync(SessionRuntime session, SessionConversation conversation)
    {
        console.Write(new Rule("[bold]Ende der Session[/]").LeftJustified());
        try
        {
            var changes = await session.ChangesAsync(baseCommit: null, CancellationToken.None);
            if (changes.Stat.Length == 0 && changes.NewFiles.Count == 0)
            {
                Info("Keine Änderungen im Workspace.");
            }

            if (changes.Stat.Length > 0)
            {
                Info("Geänderte Dateien (git diff --stat):");
                view.Info(changes.Stat);
            }

            if (changes.NewFiles.Count > 0)
            {
                Info("Neue Dateien:");
                view.Info(string.Join('\n', changes.NewFiles.Select(file => " " + file)));
            }
        }
        catch (Exception exception) when (exception is SessionStartException or Sandbox.SandboxException or InvalidOperationException or IOException)
        {
            view.Info("Die Änderungen liessen sich nicht zusammenfassen: " + exception.Message, new Style(Color.Yellow));
        }

        var usage = conversation.Loop.Usage;
        Info($"Nichts wurde committet. Kosten der Session: {SessionView.Cost(usage.CostUsd, usage.CostIsEstimate)}");
        Info($"Fortsetzen mit: werkbank resume {conversation.SessionId}");
    }

    private void Info(string text) => view.Info(text, Dim);

    private void Error(string message) => view.Info(message, new Style(Color.Red));
}

/// <summary>Limits of an interactive run.</summary>
internal static class AgentOptionsDefaults
{
    /// <summary>Model requests per input (plan.md, section 3).</summary>
    public const int MaxTurns = 50;
}
