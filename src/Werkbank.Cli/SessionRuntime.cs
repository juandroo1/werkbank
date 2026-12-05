using System.Text;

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

/// <summary>A session cannot start; the message is for the person.</summary>
public sealed class SessionStartException(string message) : Exception(message);

/// <summary>Where and how a session runs.</summary>
/// <param name="SystemPrompt">The frozen prompt of a resumed session; null to build a new one.</param>
/// <param name="DisabledTools">Tools left out by an ablation; null for those of the settings. <c>resume</c> passes those of the transcript.</param>
public sealed record SessionPlace(
    string SessionId, string Workspace, bool AllowNetwork, string? Image = null, string? SystemPrompt = null, IReadOnlySet<string>? DisabledTools = null);

/// <summary>One conversation: its transcript, loop, gate and todo list.</summary>
public sealed record SessionConversation(TranscriptWriter Writer, AgentLoop Loop, PermissionGate Gate, TodoList Todos)
{
    public string SessionId => Writer.SessionId;
}

/// <summary>What changed in the workspace, found by git in the sandbox.</summary>
public sealed record WorkspaceChanges(string Stat, IReadOnlyList<string> NewFiles);

/// <summary>A diff for the result of <c>run</c>, limited in size.</summary>
public sealed record WorkspaceDiff(string Text, bool Truncated);

/// <summary>
/// What the interactive session and <c>run</c> share (plan.md, decision log): checks of the workspace, rules, system
/// prompt, model client, sandbox with the Git check inside it, the conversations, and the changes at the end. Git runs
/// only in the sandbox, with fixed arguments.
/// </summary>
public sealed class SessionRuntime : IAsyncDisposable
{
    public const string NotAGitRepo = "Der Workspace ist kein Git-Repo. Lege eines an (git init) und starte Werkbank neu.";

    /// <summary>Largest diff in the result of <c>run</c>.</summary>
    public const int MaxDiffChars = 1_000_000;

    /// <summary>New files whose content goes into the diff of <c>run</c>.</summary>
    public const int MaxNewFileDiffs = 200;

    /// <summary>The tree of a repository without commits.</summary>
    public const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";

    private const string SandboxWorkspace = "/workspace";

    private static readonly string[] DiffOptions = ["--no-color", "--no-ext-diff", "--no-textconv"];

    private readonly CliContext context;
    private readonly WerkbankSettings settings;
    private readonly ModelPricing pricing;
    private readonly IFileChangeObserver? files;
    private readonly ICommandOutputObserver? commands;

    private SessionRuntime(CliContext context, WerkbankSettings settings, IFileChangeObserver? files, ICommandOutputObserver? commands)
    {
        this.context = context;
        this.settings = settings;
        this.files = files;
        this.commands = commands;
        pricing = ModelPricing.WithOverrides(ModelPricing.ParseOverrides(settings.ModelPrices).Prices);
    }

    public required PathGuard Guard { get; init; }

    public required LoadedRules Rules { get; init; }

    public required IModelClient Model { get; init; }

    public required ISandbox Sandbox { get; init; }

    public required string SystemPrompt { get; init; }

    public required string Image { get; init; }

    public required bool AllowNetwork { get; init; }

    /// <summary>Tools left out by an ablation (plan.md, section 8).</summary>
    public IReadOnlySet<string> DisabledTools { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Warnings while building the system prompt, for the person.</summary>
    public IReadOnlyList<string> PromptWarnings { get; init; } = [];

    /// <summary>The start mode of <c>WERKBANK_DEFAULT_MODE</c>.</summary>
    public static PermissionMode DefaultMode(WerkbankSettings settings) =>
        PermissionModes.TryParse(WerkbankConfiguration.Name(settings.DefaultMode), out var mode) ? mode : PermissionMode.Default;

    /// <summary>Checks the workspace and starts the sandbox.</summary>
    /// <param name="progress">Learns what is happening, e.g. that the sandbox starts.</param>
    /// <exception cref="SessionStartException">The session cannot start; nothing is left running.</exception>
    public static async Task<SessionRuntime> StartAsync(
        CliContext context,
        WerkbankSettings settings,
        SessionPlace place,
        IFileChangeObserver? files = null,
        ICommandOutputObserver? commands = null,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(place);

        var root = Path.GetFullPath(place.Workspace);
        CheckWorkspace(root);

        var guard = new PathGuard(root);
        LoadedRules rules;
        try
        {
            rules = RuleFiles.Load(context.UserRulesFile, guard);
        }
        catch (PermissionConfigException exception)
        {
            throw new SessionStartException(exception.Message);
        }

        var image = place.Image ?? SandboxImages.ForWorkspace(root);
        var disabledTools = place.DisabledTools ?? settings.DisabledTools;
        var prompt = place.SystemPrompt is { } frozen
            ? new BuiltSystemPrompt(frozen, [])
            : global::Werkbank.Tools.Prompts.SystemPrompt.Build(
                new SystemPromptEnvironment(DateOnly.FromDateTime(context.Time.GetLocalNow().DateTime), SandboxImages.Language(image), image, place.AllowNetwork)
                {
                    DisabledTools = disabledTools,
                },
                guard);

        IModelClient model;
        try
        {
            model = context.CreateModel(settings);
        }
        catch (InvalidOperationException exception)
        {
            throw new SessionStartException(exception.Message);
        }

        ISandbox? sandbox = null;
        try
        {
            progress?.Invoke($"Starte die Sandbox ({image}) …");
            sandbox = await context.StartSandboxAsync(
                new SandboxStart(place.SessionId, root, new SandboxOptions
                {
                    Image = image,
                    AllowNetwork = place.AllowNetwork,
                    WorkspaceLimit = settings.WorkspaceMaxMb * 1024L * 1024L,
                }),
                cancellationToken);
            var top = await sandbox.GitAsync(["rev-parse", "--show-toplevel"], cancellationToken);
            if (top.ExitCode != 0 || top.Stdout.Trim() != SandboxWorkspace)
            {
                throw new SessionStartException(NotAGitRepo);
            }
        }
        catch (Exception exception) when (exception is SessionStartException or SandboxException or OperationCanceledException)
        {
            if (sandbox is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }

            (model as IDisposable)?.Dispose();
            throw exception is SandboxException ? new SessionStartException($"Die Sandbox liess sich nicht starten: {exception.Message}") : exception;
        }

        return new SessionRuntime(context, settings, files, commands)
        {
            Guard = guard,
            Rules = rules,
            Model = model,
            Sandbox = sandbox,
            SystemPrompt = prompt.Text,
            Image = image,
            AllowNetwork = place.AllowNetwork,
            DisabledTools = disabledTools,
            PromptWarnings = prompt.Warnings,
        };
    }

    /// <summary>The workspace exists and has <c>.git</c>; git itself checks it later in the sandbox.</summary>
    /// <exception cref="SessionStartException">It does not.</exception>
    public static void CheckWorkspace(string workspace)
    {
        var root = Path.GetFullPath(workspace);
        if (!Directory.Exists(root))
        {
            throw new SessionStartException($"Den Workspace {root} gibt es nicht.");
        }

        // Only a look at the file system; git itself runs in the sandbox.
        if (!Path.Exists(Path.Join(root, ".git")))
        {
            throw new SessionStartException(NotAGitRepo);
        }
    }

    /// <summary>A new conversation with its own transcript, grants, read tracker and todo list (start and /clear).</summary>
    /// <param name="prompt">Null headless: what needs approval is denied.</param>
    public SessionConversation NewConversation(PermissionMode mode, IApprovalPrompt? prompt, int maxTurns, decimal? maxCostUsd, string? sessionId = null)
    {
        var todos = new TodoList();
        var tools = Tools(todos);
        var options = new AgentOptions
        {
            Model = settings.Model,
            SystemPrompt = SystemPrompt,
            Effort = settings.Effort,
            RefusalFallback = settings.RefusalFallback,
            MaxTurns = maxTurns,
            MaxCostUsd = maxCostUsd,
            Compaction = Compaction(),
            TodoState = TodoState(todos),
            PromptCaching = settings.PromptCaching,
        };
        var writer = context.Sessions.Create(
            settings.Backend, Guard.Root, options, [.. tools.Select(tool => tool.Definition)], context.Time,
            AllowNetwork, Image, sessionId ?? Core.Sessions.SessionId.New(context.Time));
        var gate = Gate(writer, mode, prompt);
        var loop = new AgentLoop(Model, new ToolDispatcher(tools, gate), options, pricing, writer, context.Time);
        loop.AnnounceMode(gate, headless: prompt is null);
        return new SessionConversation(writer, loop, gate, todos);
    }

    /// <summary>Continues a saved conversation (spec AK-7.4).</summary>
    /// <exception cref="SessionStartException">The tools changed since the session began.</exception>
    public SessionConversation Resume(Transcript saved, TranscriptWriter writer, PermissionMode mode, IApprovalPrompt? prompt, int maxTurns, decimal? maxCostUsd)
    {
        ArgumentNullException.ThrowIfNull(saved);

        var todos = TodoList.FromHistory(saved.Messages);
        var gate = Gate(writer, mode, prompt);
        AgentLoop loop;
        try
        {
            loop = AgentLoop.Resume(
                saved, writer, Model, new ToolDispatcher(Tools(todos), gate), pricing, maxTurns, maxCostUsd,
                context.Time, Compaction(), TodoState(todos));
        }
        catch (SessionException exception)
        {
            throw new SessionStartException(exception.Message);
        }

        loop.AnnounceMode(gate, headless: prompt is null);
        return new SessionConversation(writer, loop, gate, todos);
    }

    /// <summary>The commit the workspace starts from, or the empty tree without one.</summary>
    public async Task<string> BaseCommitAsync(CancellationToken cancellationToken)
    {
        var head = await Sandbox.GitAsync(["rev-parse", "--verify", "-q", "HEAD"], cancellationToken);
        return head.ExitCode == 0 && head.Stdout.Trim().Length > 0 ? head.Stdout.Trim() : EmptyTree;
    }

    /// <summary><c>git diff --stat</c> and the new files (spec AK-1.4).</summary>
    /// <exception cref="SessionStartException">git failed.</exception>
    public async Task<WorkspaceChanges> ChangesAsync(string? baseCommit, CancellationToken cancellationToken)
    {
        var stat = await Sandbox.GitAsync(["diff", "--stat", .. DiffOptions, .. Base(baseCommit)], cancellationToken);
        var newFiles = await NewFilesAsync(cancellationToken);
        if (stat.ExitCode != 0)
        {
            throw new SessionStartException("git meldet einen Fehler: " + stat.Stderr.Trim());
        }

        return new WorkspaceChanges(stat.Stdout.TrimEnd(), newFiles);
    }

    /// <summary>The diff against the start, new files included, limited to <see cref="MaxDiffChars"/>.</summary>
    /// <exception cref="SessionStartException">git failed.</exception>
    public async Task<WorkspaceDiff> DiffAsync(string baseCommit, CancellationToken cancellationToken)
    {
        var tracked = await Sandbox.GitAsync(["diff", .. DiffOptions, baseCommit], cancellationToken);
        if (tracked.ExitCode != 0)
        {
            throw new SessionStartException("git meldet einen Fehler: " + tracked.Stderr.Trim());
        }

        var text = new StringBuilder(tracked.Stdout);
        var truncated = false;
        var newFiles = await NewFilesAsync(cancellationToken);
        foreach (var file in newFiles.Take(MaxNewFileDiffs))
        {
            if (text.Length >= MaxDiffChars)
            {
                break;
            }

            // Exit code 1 means: there are differences.
            var created = await Sandbox.GitAsync(["diff", "--no-index", .. DiffOptions, "--", "/dev/null", file], cancellationToken);
            if (created.ExitCode is 0 or 1)
            {
                text.Append(created.Stdout);
            }
        }

        if (newFiles.Count > MaxNewFileDiffs)
        {
            text.Append($"# {newFiles.Count - MaxNewFileDiffs} more new files not shown\n");
            truncated = true;
        }

        if (text.Length > MaxDiffChars)
        {
            text.Length = MaxDiffChars;
            truncated = true;
        }

        return new WorkspaceDiff(text.ToString(), truncated);
    }

    public async ValueTask DisposeAsync()
    {
        if (Sandbox is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }

        (Model as IDisposable)?.Dispose();
    }

    private static string[] Base(string? baseCommit) => baseCommit is null ? [] : [baseCommit];

    private async Task<IReadOnlyList<string>> NewFilesAsync(CancellationToken cancellationToken)
    {
        var result = await Sandbox.GitAsync(["ls-files", "--others", "--exclude-standard", "-z"], cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new SessionStartException("git meldet einen Fehler: " + result.Stderr.Trim());
        }

        return result.Stdout.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private IReadOnlyList<ITool> Tools(TodoList todos) =>
        SessionTools.Create(Guard, new ReadTracker(), todos, Sandbox, Rules.Rules, files, commands, DisabledTools);

    private PermissionGate Gate(TranscriptWriter writer, PermissionMode mode, IApprovalPrompt? prompt) =>
        new(Guard, Rules, mode, new TranscriptAuditLog(writer), prompt);

    private CompactionSettings Compaction() => new(settings.Compaction, settings.CompactThresholdTokens, settings.CompactModel);

    private static Func<string?> TodoState(TodoList todos) => () => todos.Items.Count == 0 ? null : todos.Format();
}
