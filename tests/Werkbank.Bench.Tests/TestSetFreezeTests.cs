using Werkbank.Bench.Running;
using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Tests.Shared;

namespace Werkbank.Bench.Tests;

/// <summary><c>bench freeze</c> (task 4.5): the test set is frozen only with current baselines and not overwritten by accident.</summary>
public sealed class TestSetFreezeTests : IDisposable
{
    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-freeze-" + Guid.NewGuid().ToString("N"));
    private readonly string tasks;
    private readonly string task;
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    public TestSetFreezeTests()
    {
        tasks = Path.Join(root, "tasks");
        var created = BenchTaskFolder.Create(tasks);
        Directory.CreateDirectory(Path.Join(tasks, "test"));
        task = Path.Join(tasks, "test", BenchTaskFolder.Id);
        Directory.Move(created, task);
    }

    private string HashFile => Path.Join(root, BenchPlan.TestSetFile);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void WriteBaseline()
    {
        var errors = new List<string>();
        var loaded = BenchTask.Load(task, "test", errors) ?? throw new InvalidOperationException(string.Join(" ", errors));
        var baseline = new Baseline(loaded.Hash(), loaded.Meta.Image(), "2026-12-05T00:00:00+00:00", 3, [], ["test_hidden::test_add"]);
        File.WriteAllText(loaded.Baseline, baseline.ToJson());
    }

    private Task<int> RunAsync(params string[] args) =>
        BenchCli.RunAsync(
            [.. args, "--tasks-dir", tasks],
            new BenchContext { Output = output, Error = error, Configuration = WerkbankConfiguration.Load(new Dictionary<string, string?>(), []) },
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task Freezes_a_validated_set_and_run_accepts_it()
    {
        WriteBaseline();

        Assert.Equal(BenchCli.Ok, await RunAsync("freeze"));

        var hash = BenchPlan.SetHash(Path.Join(tasks, "test"));
        Assert.Equal(hash + "\n", File.ReadAllText(HashFile));
        Assert.Contains($"Test-Set eingefroren: {hash}", output.ToString(), StringComparison.Ordinal);
        var errors = new List<string>();
        Assert.NotNull(BenchPlan.Create(tasks, BenchPlan.Full, "test", null, null, 3, errors));
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Refuses_without_a_baseline_and_writes_nothing()
    {
        Assert.Equal(BenchCli.Error, await RunAsync("freeze"));

        Assert.Contains($"{BenchTaskFolder.Id}: baseline.json fehlt. Zuerst: bench validate --set test --task {BenchTaskFolder.Id}", error.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(HashFile));
    }

    [Fact]
    public async Task Refuses_with_an_outdated_baseline()
    {
        WriteBaseline();
        File.AppendAllText(Path.Join(task, "task.md"), "Changed after the validation.\n");

        Assert.Equal(BenchCli.Error, await RunAsync("freeze"));

        Assert.Contains("baseline.json ist veraltet", error.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(HashFile));
    }

    [Fact]
    public async Task Refuses_an_empty_set()
    {
        Directory.Delete(task, recursive: true);

        Assert.Equal(BenchCli.Error, await RunAsync("freeze"));

        Assert.Contains("Keine Aufgaben in", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Freezing_the_same_state_again_changes_nothing()
    {
        WriteBaseline();
        Assert.Equal(BenchCli.Ok, await RunAsync("freeze"));

        Assert.Equal(BenchCli.Ok, await RunAsync("freeze"));

        Assert.Contains("Test-Set ist schon mit diesem Stand eingefroren", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_set_is_only_refrozen_with_force()
    {
        WriteBaseline();
        Assert.Equal(BenchCli.Ok, await RunAsync("freeze"));
        var first = File.ReadAllText(HashFile);
        File.AppendAllText(Path.Join(task, "task.md"), "Changed after freezing.\n");
        WriteBaseline();

        var errors = new List<string>();
        Assert.Null(BenchPlan.Create(tasks, BenchPlan.Full, "test", null, null, 3, errors));
        Assert.Contains("Das Test-Set hat sich seit dem Einfrieren geändert (test-set.sha256 passt nicht).", errors);

        Assert.Equal(BenchCli.Error, await RunAsync("freeze"));
        Assert.Contains("Überschreiben nur mit --force", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(first, File.ReadAllText(HashFile));

        Assert.Equal(BenchCli.Ok, await RunAsync("freeze", "--force"));
        Assert.NotEqual(first, File.ReadAllText(HashFile));
    }

    [Fact]
    public async Task Only_the_test_set_can_be_frozen()
    {
        Assert.Equal(BenchCli.Error, await RunAsync("freeze", "--set", "dev"));
        Assert.False(File.Exists(HashFile));
    }
}
