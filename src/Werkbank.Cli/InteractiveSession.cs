using Spectre.Console;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Sessions;
using Werkbank.Permissions;
using Werkbank.Sandbox;
using Werkbank.Tools.Files;
using Werkbank.Tools.Paths;
using Werkbank.Tools.Prompts;
using Werkbank.Tools.Todo;

namespace Werkbank.Cli;

/// <summary>
/// The interactive session (spec US-1, AK-7.4, AK-7.5): checks the workspace, starts the sandbox, then reads inputs
/// and slash commands until <c>/exit</c> or the end of the input, and shows at the end what changed in the workspace.
/// Git runs only in the sandbox; nothing is committed.
/// </summary>
public sealed class InteractiveSession
{
    public const string NotAGitRepo = "Der Workspace ist kein Git-Repo. Lege eines an (git init) und starte Werkbank neu.";

    private const string SandboxWorkspace = "/workspace";

    private static readonly Style Dim = new(decoration: Decoration.Dim);

    private readonly CliContext context;
    private readonly WerkbankSettings settings;
    private readonly IAnsiConsole console;
    private readonly SessionView view;
    private readonly TerminalApprovalPrompt approval;
    private readonly ModelPricing pricing;

    private PathGuard? guard;
    private LoadedRules? rules;
    private ISandbox? sandbox;
    private IModelClient? model;
    private PermissionMode mode;
    private string systemPrompt = "";
    private string image = "";
    private bool allowNetwork;
    private Active? active;

    public InteractiveSession(CliContext context, WerkbankSettings settings)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);

        this.context = context;
        this.settings = settings;
        console = context.Console;
        view = new SessionView(console, context.Time);
        approval = new TerminalApprovalPrompt(console, view);
        pricing = ModelPricing.WithOverrides(ModelPricing.ParseOverrides(settings.ModelPrices).Prices);
        mode = PermissionModes.TryParse(WerkbankConfiguration.Name(settings.DefaultMode), out var parsed) ? parsed : PermissionMode.Default;
    }

    /// <summary>The ID of the current session; changes with <c>/clear</c>.</summary>
    public string? SessionId => active?.Writer.SessionId;

    /// <summary><c>werkbank --workspace &lt;pfad&gt;</c>.</summary>
    public async Task<int> StartAsync(string workspace, bool network, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspace);

        var root = Path.GetFullPath(workspace);
        if (!Prepare(root))
        {
            return ExitCodes.Error;
        }

        allowNetwork = network;
        image = SandboxImages.ForWorkspace(root);
        var prompt = SystemPrompt.Build(
            new SystemPromptEnvironment(DateOnly.FromDateTime(context.Time.GetLocalNow().DateTime), SandboxImages.Language(image), image, allowNetwork),
            guard!);
        systemPrompt = prompt.Text;

        var sessionId = Core.Sessions.SessionId.New(context.Time);
        try
        {
            if (!await OpenAsync(sessionId, root, cancellationToken))
            {
                return ExitCodes.Error;
            }

            active = NewConversation(sessionId);
            Banner(root, prompt.Warnings, resumedMessages: null);
            await LoopAsync(cancellationToken);
            return ExitCodes.Ok;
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
            var root = saved.Header.Workspace;
            if (!Prepare(root))
            {
                return ExitCodes.Error;
            }

            allowNetwork = saved.Header.NetworkAllowed;
            image = saved.Header.SandboxImage ?? SandboxImages.ForWorkspace(root);
            systemPrompt = saved.Header.SystemPrompt;
            if (!await OpenAsync(sessionId, root, cancellationToken))
            {
                return ExitCodes.Error;
            }

            var todos = TodoList.FromHistory(saved.Messages);
            var tools = Tools(todos);
            var gate = Gate(writer);
            AgentLoop loop;
            try
            {
                loop = AgentLoop.Resume(
                    saved, writer, model!, new ToolDispatcher(tools, gate), pricing, AgentOptionsDefaults.MaxTurns, maxCostUsd: null,
                    context.Time, Compaction(), TodoState(todos));
            }
            catch (SessionException exception)
            {
                Error(exception.Message);
                return ExitCodes.Error;
            }

            active = new Active(writer, loop, gate, todos);
            loop.AnnounceMode(gate, headless: false);
            Banner(root, [], resumedMessages: saved.Messages.Count);
            await LoopAsync(cancellationToken);
            return ExitCodes.Ok;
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

    /// <summary>Workspace, rules and model client; false after an error message.</summary>
    private bool Prepare(string root)
    {
        if (!Directory.Exists(root))
        {
            Error($"Den Workspace {root} gibt es nicht.");
            return false;
        }

        // Only a look at the file system; git itself runs in the sandbox below.
        if (!Path.Exists(Path.Join(root, ".git")))
        {
            Error(NotAGitRepo);
            return false;
        }

        if (!console.Profile.Capabilities.Interactive)
        {
            Error("Die interaktive Session braucht ein Terminal.");
            return false;
        }

        guard = new PathGuard(root);
        try
        {
            rules = RuleFiles.Load(context.UserRulesFile, guard);
        }
        catch (PermissionConfigException exception)
        {
            Error(exception.Message);
            return false;
        }

        try
        {
            model = context.CreateModel(settings);
        }
        catch (InvalidOperationException exception)
        {
            Error(exception.Message);
            return false;
        }

        return true;
    }

    /// <summary>Starts the sandbox and checks in it that the workspace is a Git repo.</summary>
    private async Task<bool> OpenAsync(string sessionId, string root, CancellationToken cancellationToken)
    {
        view.Info($"Starte die Sandbox ({image}) …", Dim);
        try
        {
            sandbox = await context.StartSandboxAsync(
                new SandboxStart(sessionId, root, new SandboxOptions
                {
                    Image = image,
                    AllowNetwork = allowNetwork,
                    WorkspaceLimit = settings.WorkspaceMaxMb * 1024L * 1024L,
                }),
                cancellationToken);
            var top = await sandbox.GitAsync(["rev-parse", "--show-toplevel"], cancellationToken);
            if (top.ExitCode != 0 || top.Stdout.Trim() != SandboxWorkspace)
            {
                Error(NotAGitRepo);
                return false;
            }
        }
        catch (SandboxException exception)
        {
            Error($"Die Sandbox liess sich nicht starten: {exception.Message}");
            return false;
        }

        return true;
    }

    /// <summary>Starts a conversation with its own transcript, grants, read tracker and todo list (start and /clear).</summary>
    private Active NewConversation(string? sessionId = null)
    {
        var todos = new TodoList();
        var tools = Tools(todos);
        var options = new AgentOptions
        {
            Model = settings.Model,
            SystemPrompt = systemPrompt,
            Effort = settings.Effort,
            RefusalFallback = settings.RefusalFallback,
            MaxTurns = AgentOptionsDefaults.MaxTurns,
            Compaction = Compaction(),
            TodoState = TodoState(todos),
        };
        var writer = context.Sessions.Create(
            settings.Backend, guard!.Root, options, [.. tools.Select(tool => tool.Definition)], context.Time,
            allowNetwork, image, sessionId ?? Core.Sessions.SessionId.New(context.Time));
        var gate = Gate(writer);
        var loop = new AgentLoop(model!, new ToolDispatcher(tools, gate), options, pricing, writer, context.Time);
        loop.AnnounceMode(gate, headless: false);
        return new Active(writer, loop, gate, todos);
    }

    private IReadOnlyList<ITool> Tools(TodoList todos) =>
        SessionTools.Create(guard!, new ReadTracker(), todos, sandbox!, rules!.Rules, view, view);

    private PermissionGate Gate(TranscriptWriter writer) => new(guard!, rules!, mode, new TranscriptAuditLog(writer), approval);

    private CompactionSettings Compaction() => new(settings.Compaction, settings.CompactThresholdTokens, settings.CompactModel);

    private static Func<string?> TodoState(TodoList todos) => () => todos.Items.Count == 0 ? null : todos.Format();

    private void Banner(string root, IReadOnlyList<string> promptWarnings, int? resumedMessages)
    {
        var session = active!;
        console.Write(new Rule("[bold]Werkbank[/]").LeftJustified());
        Info(resumedMessages is { } count
            ? $"Session {session.Writer.SessionId} fortgesetzt ({count} Nachrichten); die Sandbox ist neu."
            : $"Session {session.Writer.SessionId}");
        Info($"Workspace {root} · Modell {settings.Model} · Backend {WerkbankConfiguration.Name(settings.Backend)} · Sandbox {image}");
        if (allowNetwork)
        {
            view.Info("Netzwerk in der Sandbox ist an. Befehle des Modells können Daten senden und laden.", new Style(Color.Red, decoration: Decoration.Bold));
        }

        if (rules!.Files.Count > 0)
        {
            Info("Regeln: " + string.Join(", ", rules.Files));
        }

        foreach (var warning in rules.Warnings.Concat(promptWarnings))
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
                    line = await TerminalInput.ReadLineAsync(console, PromptMarkup(), input.Token);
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
        (allowNetwork ? "[red bold][[Netzwerk an]][/] " : "") + $"[dim]{Markup.Escape(mode.Name())}[/] [bold]werkbank ›[/] ";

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
        table.AddRow("/mode [[plan|default|auto-edit|auto]]", "Berechtigungsmodus anzeigen oder wechseln");
        table.AddRow("/cost", "Tokens und Kosten dieser Session");
        table.AddRow("/compact", "Verlauf jetzt durch eine Zusammenfassung ersetzen");
        table.AddRow("/clear", "Neue Session im selben Container beginnen");
        table.AddRow("/todo", "Todo-Liste des Modells anzeigen");
        table.AddRow("/help", "Diese Hilfe");
        table.AddRow("/exit", "Session beenden und Änderungen zusammenfassen");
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
        active = NewConversation();
        Info($"Neue Session {active.Writer.SessionId}. Die bisherige lässt sich mit werkbank resume {previous.Writer.SessionId} fortsetzen.");
    }

    /// <summary>Summary of the changes (spec AK-1.4), then everything is closed.</summary>
    private async Task CloseAsync()
    {
        try
        {
            if (active is not null && sandbox is not null)
            {
                await SummaryAsync(sandbox, active);
            }
        }
        finally
        {
            active?.Writer.Dispose();
            if (sandbox is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }

            (model as IDisposable)?.Dispose();
        }
    }

    private async Task SummaryAsync(ISandbox box, Active session)
    {
        console.Write(new Rule("[bold]Ende der Session[/]").LeftJustified());
        try
        {
            var stat = await box.GitAsync(["diff", "--stat"], CancellationToken.None);
            var untracked = await box.GitAsync(["ls-files", "--others", "--exclude-standard"], CancellationToken.None);
            if (stat.ExitCode != 0 || untracked.ExitCode != 0)
            {
                view.Info("git meldet einen Fehler: " + (stat.ExitCode != 0 ? stat.Stderr : untracked.Stderr).Trim(), new Style(Color.Yellow));
            }
            else if (stat.Stdout.Trim().Length == 0 && untracked.Stdout.Trim().Length == 0)
            {
                Info("Keine Änderungen im Workspace.");
            }
            else
            {
                if (stat.Stdout.Trim().Length > 0)
                {
                    Info("Geänderte Dateien (git diff --stat):");
                    view.Info(stat.Stdout.TrimEnd());
                }

                if (untracked.Stdout.Trim().Length > 0)
                {
                    Info("Neue Dateien:");
                    view.Info(string.Join('\n', untracked.Stdout.Trim().Split('\n').Select(file => " " + file.TrimEnd())));
                }
            }
        }
        catch (Exception exception) when (exception is SandboxException or InvalidOperationException or IOException)
        {
            view.Info("Die Änderungen liessen sich nicht zusammenfassen: " + exception.Message, new Style(Color.Yellow));
        }

        var usage = session.Loop.Usage;
        Info($"Nichts wurde committet. Kosten der Session: {SessionView.Cost(usage.CostUsd, usage.CostIsEstimate)}");
        Info($"Fortsetzen mit: werkbank resume {session.Writer.SessionId}");
    }

    private void Info(string text) => view.Info(text, Dim);

    private void Error(string message) => view.Info(message, new Style(Color.Red));

    private sealed record Active(TranscriptWriter Writer, AgentLoop Loop, PermissionGate Gate, TodoList Todos);
}

/// <summary>Limits of an interactive run.</summary>
internal static class AgentOptionsDefaults
{
    /// <summary>Model requests per input (plan.md, section 3).</summary>
    public const int MaxTurns = 50;
}
