using System.Text.Json;

using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;
using Werkbank.Core.Processes;
using Werkbank.Sandbox;
using Werkbank.Tests.Shared;

namespace Werkbank.Bench.Tests;

/// <summary>A bench with the fixture task, a fake sandbox and the replay model: no Docker, no API.</summary>
internal sealed class BenchFixture : IDisposable
{
    public const string Model = "claude-sonnet-5-5";

    public const string Head = "1111111111111111111111111111111111111111";

    public BenchFixture()
    {
        TaskDirectory = BenchTaskFolder.Create(Tasks);
        BenchTaskFolder.Write(Root, "suites/smoke.txt", "# smoke\n" + BenchTaskFolder.Id + "\n");
        WriteBaseline();
    }

    public string Root { get; } = Path.Join(Path.GetTempPath(), "werkbank-bench-run-" + Guid.NewGuid().ToString("N"));

    public string Tasks => Path.Join(Root, "tasks");

    public string Results => Path.Join(Root, "results");

    public string Work => Path.Join(Root, "work");

    public string TaskDirectory { get; }

    public StringWriter Output { get; } = new();

    public StringWriter Error { get; } = new();

    public Dictionary<string, string?> Environment => environment ??= new()
    {
        ["BENCH_WORK_DIR"] = Work,
        ["WERKBANK_LLM_BACKEND"] = "api",
        ["ANTHROPIC_API_KEY"] = "sk-ant-test-not-a-key",
        ["WERKBANK_MODEL"] = Model,
        ["BENCH_REPEATS"] = "2",
    };

    private Dictionary<string, string?>? environment;

    /// <summary>One script per agent run, in order.</summary>
    public Queue<ModelResponse[]> Scripts { get; } = new();

    public List<ReplayModelClient> Models { get; } = [];

    public List<FakeBenchSandbox> Sandboxes { get; } = [];

    /// <summary>What the test command reports, from the workspace as the test sandbox sees it.</summary>
    public Func<string, IReadOnlyDictionary<string, bool>> Tests { get; set; } = workspace => new Dictionary<string, bool>
    {
        ["test_calc::test_mul"] = File.Exists(Path.Join(workspace, "test_calc.py")) && File.ReadAllText(Path.Join(workspace, "test_calc.py")) == BenchTaskFolder.VisibleTest,
        ["test_hidden::test_add"] = File.Exists(Path.Join(workspace, "test_hidden.py")) && File.ReadAllText(Path.Join(workspace, "calc.py")).Contains("a + b", StringComparison.Ordinal),
    };

    /// <summary>Called when the test sandbox runs the tests, with the workspace as it is then.</summary>
    public Action<string>? OnTest { get; set; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public BenchContext Context() => new()
    {
        Output = Output,
        Error = Error,
        Configuration = WerkbankConfiguration.Load(Environment, []),
        Runner = new FakeProcessRunner(),
        SandboxStarter = (workspace, options, _) =>
        {
            var sandbox = new FakeBenchSandbox(this, workspace, options);
            Sandboxes.Add(sandbox);
            return System.Threading.Tasks.Task.FromResult<ISandbox>(sandbox);
        },
        AgentSandboxFactory = (start, _) =>
        {
            var sandbox = new FakeBenchSandbox(this, start.Workspace, start.Options);
            Sandboxes.Add(sandbox);
            return System.Threading.Tasks.Task.FromResult<ISandbox>(sandbox);
        },
        ModelFactory = _ =>
        {
            var model = new ReplayModelClient(new ReplayScript(Scripts.Count > 0 ? Scripts.Dequeue() : [Answer("Nichts zu tun.")]));
            Models.Add(model);
            return model;
        },
        Time = TimeProvider.System,
    };

    public Task<int> RunAsync(params string[] args) =>
        BenchCli.RunAsync([.. args, "--tasks-dir", Tasks, "--results-dir", Results], Context(), Token);

    public BenchTask Task()
    {
        var errors = new List<string>();
        return BenchTask.Load(TaskDirectory, "dev", errors) ?? throw new InvalidOperationException(string.Join(" ", errors));
    }

    public void WriteBaseline()
    {
        var task = Task();
        var baseline = new Baseline(task.Hash(), task.Meta.Image(), "2026-12-04T00:00:00+00:00", 1, ["test_calc::test_mul"], ["test_hidden::test_add"]);
        File.WriteAllText(task.Baseline, baseline.ToJson());
    }

    /// <summary>Reads calc.py, then fixes the bug: a run that passes.</summary>
    public static ModelResponse[] Fix() =>
    [
        ToolCall("toolu_1", "read_file", new { path = "calc.py" }),
        ToolCall("toolu_2", "edit_file", new { path = "calc.py", old_text = "return a - b", new_text = "return a + b" }),
        Answer("Fertig: add addiert jetzt."),
    ];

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

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

/// <summary>
/// Stands in for a container: git and the test command act on the workspace directly. <c>git init</c> creates
/// <c>.git</c>, the test command empties the results directory and writes JUnit XML as the fixture says.
/// </summary>
internal sealed class FakeBenchSandbox(BenchFixture fixture, string workspace, SandboxOptions options) : ISandbox, IAsyncDisposable
{
    public string Workspace { get; } = workspace;

    public SandboxOptions Options { get; } = options;

    public List<string> Git { get; } = [];

    public List<string> Commands { get; } = [];

    public bool Disposed { get; private set; }

    public Task<CommandResult> RunAsync(string command, TimeSpan timeout, Action<string>? onOutput = null, CancellationToken cancellationToken = default)
    {
        Commands.Add(command);
        var results = Path.Join(Workspace, ".werkbank", "bench", "results");
        if (command.StartsWith("rm -rf /workspace/.werkbank/bench/results && mkdir -p /workspace/.werkbank/bench/results && (", StringComparison.Ordinal))
        {
            if (Directory.Exists(results))
            {
                Directory.Delete(results, recursive: true);
            }

            Directory.CreateDirectory(results);
            fixture.OnTest?.Invoke(Workspace);
            var tests = fixture.Tests(Workspace);
            var cases = string.Concat(tests.Select(test =>
            {
                var parts = test.Key.Split("::");
                return test.Value
                    ? $"<testcase classname=\"{parts[0]}\" name=\"{parts[1]}\"/>"
                    : $"<testcase classname=\"{parts[0]}\" name=\"{parts[1]}\"><failure message=\"nope\"/></testcase>";
            }));
            File.WriteAllText(Path.Join(results, "junit.xml"), $"<testsuites><testsuite name=\"pytest\">{cases}</testsuite></testsuites>");
            var exit = tests.Values.All(passed => passed) ? 0 : 1;
            return Task.FromResult(new CommandResult(CommandStatus.Completed, exit, "tests ran\n", TimeSpan.FromMilliseconds(5)));
        }

        return Task.FromResult(new CommandResult(CommandStatus.Completed, 0, "ok\n", TimeSpan.FromMilliseconds(5)));
    }

    public Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        var command = string.Join(' ', arguments);
        Git.Add(command);
        if (command == "init -q")
        {
            Directory.CreateDirectory(Path.Join(Workspace, ".git"));
        }

        return Task.FromResult(command switch
        {
            "rev-parse --show-toplevel" => new ProcessResult(0, "/workspace\n", ""),
            "rev-parse --verify -q HEAD" => new ProcessResult(0, BenchFixture.Head + "\n", ""),
            _ when command.StartsWith("diff --no-color", StringComparison.Ordinal) => new ProcessResult(0, "diff --git a/calc.py b/calc.py\n", ""),
            _ => new ProcessResult(0, "", ""),
        });
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}
