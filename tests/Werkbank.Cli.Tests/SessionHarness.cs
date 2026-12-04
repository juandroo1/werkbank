using System.Text.Json;

using Spectre.Console.Testing;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;
using Werkbank.Tests.Shared;

namespace Werkbank.Cli.Tests;

/// <summary>A workspace with <c>.git</c>, a session store, a fake sandbox and a terminal for the interactive session.</summary>
public sealed class SessionHarness : IDisposable
{
    public const string Model = "claude-sonnet-5-5";

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-session-");

    public SessionHarness()
    {
        Workspace = Directory.CreateDirectory(Path.Join(root.FullName, "repo")).FullName;
        Directory.CreateDirectory(Path.Join(Workspace, ".git"));
        Store = new SessionStore(Path.Join(root.FullName, "sessions"));
        Console.Interactive();
        Console.Width(160);
    }

    public string Workspace { get; }

    public SessionStore Store { get; }

    public TestConsole Console { get; } = new();

    public Interrupts Interrupts { get; } = new();

    public List<FakeSandbox> Sandboxes { get; } = [];

    public List<SandboxStart> Starts { get; } = [];

    /// <summary>What the next sandboxes answer to git and commands.</summary>
    public Func<FakeSandbox> NewSandbox { get; set; } = () => new FakeSandbox();

    public Dictionary<string, string?> Environment { get; } = new() { ["WERKBANK_MODEL"] = Model };

    public IModelClient? ModelClient { get; set; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public ReplayModelClient Replay(params ModelResponse[] responses)
    {
        var replay = new ReplayModelClient(new ReplayScript(responses));
        ModelClient = replay;
        return replay;
    }

    /// <summary>The answer to the network question at the start; null pushes nothing.</summary>
    public string? NetworkAnswer { get; set; } = "";

    private readonly List<Action> input = [];

    /// <summary>Lines typed into the next command; pushed when it runs, after the answer to the network question.</summary>
    public void Type(params string[] lines)
    {
        foreach (var line in lines)
        {
            input.Add(() => Console.Input.PushTextWithEnter(line));
        }
    }

    public void Key(ConsoleKey key) => input.Add(() => Console.Input.PushKey(key));

    public Task<int> RunAsync(params string[] args)
    {
        foreach (var push in input)
        {
            push();
        }

        input.Clear();
        return Run(args);
    }

    private Task<int> Run(string[] args) =>
        WerkbankCli.RunAsync(
            args,
            new CliContext
            {
                Output = Output,
                Error = Error,
                Console = Console,
                Configuration = WerkbankConfiguration.Load(Environment, []),
                Runner = new FakeProcessRunner(),
                Sessions = Store,
                Interrupts = Interrupts,
                UserRulesFile = null,
                ModelFactory = _ => ModelClient ?? throw new InvalidOperationException("Kein Modell im Test."),
                SandboxFactory = (start, _) =>
                {
                    Starts.Add(start);
                    var sandbox = NewSandbox();
                    Sandboxes.Add(sandbox);
                    return Task.FromResult<ISandbox>(sandbox);
                },
            },
            Token);

    public Task<int> StartAsync(params string[] extra)
    {
        if (NetworkAnswer is { } answer && !extra.Contains("--allow-network"))
        {
            Console.Input.PushTextWithEnter(answer);
        }

        return RunAsync(["--workspace", Workspace, .. extra]);
    }

    public StringWriter Output { get; } = new();

    public StringWriter Error { get; } = new();

    public string Screen => Console.Output;

    public IReadOnlyList<string> SessionIds()
    {
        var directory = Path.Join(root.FullName, "sessions");
        return Directory.Exists(directory)
            ? [.. Directory.EnumerateFiles(directory, "*.jsonl").Select(file => Path.GetFileNameWithoutExtension(file)).Order()]
            : [];
    }

    public void Dispose()
    {
        Console.Dispose();
        root.Delete(recursive: true);
    }

    public static ModelResponse Answer(string text) => Response(StopReason.EndTurn, new TextBlock(text));

    public static ModelResponse ToolCall(string id, string tool, object input) =>
        Response(StopReason.ToolUse, new ToolUseBlock(id, tool, JsonSerializer.SerializeToElement(input)));

    public static ModelResponse Response(StopReason reason, params ContentBlock[] content) => new()
    {
        Model = Model,
        Content = content,
        StopReason = reason,
        Usage = [new ModelUsage(Model, new TokenUsage(1_000, 100, 0, 0))],
    };

    public static string Text(ChatMessage message) => Assert.IsType<TextBlock>(Assert.Single(message.Content)).Text;

    public sealed class FakeSandbox : ISandbox, IAsyncDisposable
    {
        public SandboxOptions Options { get; } = new() { Image = SandboxImages.Python };

        public string TopLevel { get; init; } = "/workspace";

        public string DiffStat { get; init; } = "";

        public string Untracked { get; init; } = "";

        public CommandResult Command { get; init; } = new(CommandStatus.Completed, 0, "ok\n", TimeSpan.FromMilliseconds(5));

        public List<string> Commands { get; } = [];

        public List<string> Git { get; } = [];

        /// <summary>Answers to further git commands, by their arguments joined with spaces.</summary>
        public Dictionary<string, ProcessResult> GitAnswers { get; } = [];

        public bool Disposed { get; private set; }

        public Task<CommandResult> RunAsync(string command, TimeSpan timeout, Action<string>? onOutput = null, CancellationToken cancellationToken = default)
        {
            Commands.Add(command);
            onOutput?.Invoke(Command.Output);
            return Task.FromResult(Command);
        }

        public Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            var command = string.Join(' ', arguments);
            Git.Add(command);
            if (GitAnswers.TryGetValue(command, out var answer))
            {
                return Task.FromResult(answer);
            }

            return Task.FromResult(command switch
            {
                "rev-parse --show-toplevel" => TopLevel.Length == 0 ? new ProcessResult(128, "", "fatal: not a git repository") : new ProcessResult(0, TopLevel + "\n", ""),
                "diff --stat --no-color --no-ext-diff --no-textconv" => new ProcessResult(0, DiffStat, ""),
                "ls-files --others --exclude-standard -z" => new ProcessResult(0, Untracked.Replace('\n', '\0'), ""),
                _ => new ProcessResult(1, "", "unexpected"),
            });
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
