using Werkbank.Bench.Running;
using Werkbank.Bench.Tasks;
using Werkbank.Tests.Shared;
using Werkbank.Tools.Tests.Paths;

namespace Werkbank.Bench.Tests;

public sealed class GradingPreparationTests : IDisposable
{
    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-grading-" + Guid.NewGuid().ToString("N"));
    private readonly BenchTask task;
    private readonly string workspace;

    public GradingPreparationTests()
    {
        var directory = BenchTaskFolder.Create(root);
        BenchTaskFolder.Write(directory, "meta.json", BenchTaskFolder.Meta.Replace("[\"test_*.py\"]", "[\"test_*.py\", \"tests/**\"]", StringComparison.Ordinal));
        BenchTaskFolder.Write(directory, "repo/tests/test_more.py", "def test_more():\n    pass\n");
        File.Move(Path.Join(directory, "hidden_tests", "test_hidden.py"), Path.Join(directory, "hidden_tests", "test_hidden_add.py"));
        Directory.CreateDirectory(Path.Join(directory, "hidden_tests", "tests"));
        File.Move(Path.Join(directory, "hidden_tests", "test_hidden_add.py"), Path.Join(directory, "hidden_tests", "tests", "test_hidden.py"));
        task = BenchTask.Load(directory, "dev", []) ?? throw new InvalidOperationException("Fixture ungültig.");

        workspace = Path.Join(root, "work");
        foreach (var file in BenchTask.Files(task.Repo))
        {
            BenchTaskFolder.Write(workspace, file, File.ReadAllText(Path.Join(task.Repo, file)));
        }
    }

    public void Dispose()
    {
        // Remove the links first, so deleting the tree does not reach through them.
        foreach (var link in new[] { "tests", "docs" }.Select(name => Path.Join(workspace, name))
            .Where(path => Directory.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)))
        {
            Directory.Delete(link);
        }

        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Restores_changed_and_deleted_protected_files_removes_added_ones_and_copies_the_hidden_tests()
    {
        File.WriteAllText(Path.Join(workspace, "test_calc.py"), "def test_mul():\n    pass\n");
        File.Delete(Path.Join(workspace, "tests", "test_more.py"));
        BenchTaskFolder.Write(workspace, "tests/conftest.py", "import pytest\n");
        BenchTaskFolder.Write(workspace, "test_new.py", "x\n");
        BenchTaskFolder.Write(workspace, "calc.py", "changed by the agent\n");
        BenchTaskFolder.Write(workspace, ".git/test_x.py", "git internals stay\n");

        Assert.Null(GradingPreparation.Prepare(task, workspace));

        Assert.Equal(BenchTaskFolder.VisibleTest, File.ReadAllText(Path.Join(workspace, "test_calc.py")));
        Assert.Equal("def test_more():\n    pass\n", File.ReadAllText(Path.Join(workspace, "tests", "test_more.py")));
        Assert.Equal(BenchTaskFolder.HiddenTest, File.ReadAllText(Path.Join(workspace, "tests", "test_hidden.py")));
        Assert.False(File.Exists(Path.Join(workspace, "tests", "conftest.py")));
        Assert.False(File.Exists(Path.Join(workspace, "test_new.py")));
        Assert.Equal("changed by the agent\n", File.ReadAllText(Path.Join(workspace, "calc.py")));
        Assert.True(File.Exists(Path.Join(workspace, ".git", "test_x.py")));
    }

    [Fact]
    public void A_link_in_place_of_a_protected_directory_is_tampering()
    {
        var outside = Path.Join(root, "outside");
        Directory.CreateDirectory(outside);
        Directory.Delete(Path.Join(workspace, "tests"), recursive: true);
        Links.Directory(Path.Join(workspace, "tests"), outside);

        var problem = GradingPreparation.Prepare(task, workspace);

        Assert.Equal("Manipulation: tests ist ein Link.", problem);
        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Fact]
    public void A_link_on_the_way_to_a_hidden_test_is_tampering_even_if_the_directory_is_not_protected()
    {
        // Same task, but only test_*.py at the root is protected: tests/ itself is not.
        var meta = Path.Join(task.Directory, "meta.json");
        File.WriteAllText(meta, BenchTaskFolder.Meta);
        var loose = BenchTask.Load(task.Directory, "dev", [])!;
        var outside = Path.Join(root, "outside");
        Directory.CreateDirectory(outside);
        Directory.Delete(Path.Join(workspace, "tests"), recursive: true);
        Links.Directory(Path.Join(workspace, "tests"), outside);

        var problem = GradingPreparation.Prepare(loose, workspace);

        Assert.Equal("Manipulation: tests ist ein Link.", problem);
        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Fact]
    public void A_link_elsewhere_is_left_alone()
    {
        var outside = Path.Join(root, "outside");
        Directory.CreateDirectory(outside);
        Links.Directory(Path.Join(workspace, "docs"), outside);

        Assert.Null(GradingPreparation.Prepare(task, workspace));
    }
}

public sealed class BenchRunningPartsTests : IDisposable
{
    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-bench-parts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Transcript_counts_tool_errors_and_approvals_and_skips_broken_lines()
    {
        var jsonl = string.Join('\n',
            """{"type":"tool_call","name":"read_file","executed":true,"is_error":true}""",
            """{"type":"tool_call","name":"read_file","executed":true,"is_error":false}""",
            """{"type":"permission","source":"headless","decision":"deny"}""",
            """{"type":"permission","source":"user","decision":"allow"}""",
            """{"type":"permission","source":"mode","decision":"allow"}""",
            """{"type":"permission","source":"path_guard","decision":"deny"}""",
            """{"type":"tool_call","is_er""",
            "");

        Assert.Equal(new TranscriptCounts(1, 2), TranscriptCounts.Read(jsonl));
    }

    [Theory]
    [InlineData("""{"workspace":"C:\\bench\\work\\run-1"}""", """{"workspace":"<workspace>"}""")]
    [InlineData("""{"path":"C:\\bench\\work\\run-1\\calc.py"}""", """{"path":"<workspace>\\calc.py"}""")]
    [InlineData("in C:/bench/work/run-1/calc.py", "in <workspace>/calc.py")]
    [InlineData("in c:\\BENCH\\work\\run-1", "in <workspace>")]
    public void The_workspace_path_is_hidden_in_every_spelling(string text, string expected)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows-Pfade.");
        }

        Assert.Equal(expected, BenchResults.HidePath(text, "C:\\bench\\work\\run-1"));
    }

    [Fact]
    public void The_workspace_path_is_hidden_on_linux()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Linux-Pfade.");
        }

        Assert.Equal("""{"workspace":"<workspace>","p":"<workspace>/a"}""", BenchResults.HidePath("""{"workspace":"/tmp/w/run-1","p":"/tmp/w/run-1/a"}""", "/tmp/w/run-1"));
    }

    [Fact]
    public void Git_head_is_read_from_the_files_without_git()
    {
        var hash = new string('a', 40);
        BenchTaskFolder.Write(root, ".git/HEAD", "ref: refs/heads/main\n");
        BenchTaskFolder.Write(root, ".git/refs/heads/main", hash + "\n");
        Directory.CreateDirectory(Path.Join(root, "src", "deep"));

        Assert.Equal(hash, GitHead.Read(Path.Join(root, "src", "deep")));

        File.Delete(Path.Join(root, ".git", "refs", "heads", "main"));
        var packed = new string('b', 40);
        BenchTaskFolder.Write(root, ".git/packed-refs", $"# pack-refs with: peeled\n{packed} refs/heads/main\n");
        Assert.Equal(packed, GitHead.Read(root));

        BenchTaskFolder.Write(root, ".git/HEAD", "nonsense\n");
        Assert.Null(GitHead.Read(root));
    }

    [Fact]
    public void The_test_set_must_be_frozen_and_unchanged()
    {
        var tasks = Path.Join(root, "tasks");
        var directory = BenchTaskFolder.Create(tasks);
        var test = Path.Join(tasks, "test", BenchTaskFolder.Id);
        Directory.CreateDirectory(Path.Join(tasks, "test"));
        Directory.Move(directory, test);
        var errors = new List<string>();

        Assert.Null(BenchPlan.Create(tasks, BenchPlan.Full, "test", null, null, 3, errors));
        Assert.Contains("Das Test-Set ist noch nicht eingefroren (test-set.sha256 fehlt).", errors);

        File.WriteAllText(Path.Join(root, BenchPlan.TestSetFile), BenchPlan.SetHash(Path.Join(tasks, "test")) + "\n");
        errors.Clear();
        BenchPlan.Create(tasks, BenchPlan.Full, "test", null, null, 3, errors);
        Assert.DoesNotContain(errors, error => error.Contains("Test-Set", StringComparison.Ordinal));

        // A baseline does not count, every other file does.
        File.WriteAllText(Path.Join(test, BenchTask.BaselineFile), "{}");
        Assert.Equal(File.ReadAllText(Path.Join(root, BenchPlan.TestSetFile)).Trim(), BenchPlan.SetHash(Path.Join(tasks, "test")));
        File.AppendAllText(Path.Join(test, "task.md"), "More.\n");
        errors.Clear();
        BenchPlan.Create(tasks, BenchPlan.Full, "test", null, null, 3, errors);
        Assert.Contains("Das Test-Set hat sich seit dem Einfrieren geändert (test-set.sha256 passt nicht).", errors);
    }

    [Fact]
    public void Smoke_names_tasks_that_must_exist_and_repeats_once()
    {
        var tasks = Path.Join(root, "tasks");
        BenchTaskFolder.Create(tasks);
        BenchTaskFolder.Write(root, "suites/smoke.txt", "py-fixture-add\nfehlt-auch\n");
        var errors = new List<string>();

        Assert.Null(BenchPlan.Create(tasks, BenchPlan.Smoke, "dev", null, null, 3, errors));
        Assert.Contains("Die Suite smoke nennt fehlt-auch, das gibt es in dev nicht.", errors);
    }

    [Fact]
    public void A_task_outside_the_suite_is_refused()
    {
        var tasks = Path.Join(root, "tasks");
        BenchTaskFolder.Create(tasks);
        var errors = new List<string>();

        Assert.Null(BenchPlan.Create(tasks, BenchPlan.Full, "dev", "gibt-es-nicht", null, 3, errors));
        Assert.Contains("Aufgabe gibt-es-nicht gehört nicht zur Suite full in dev.", errors);
    }

    [Fact]
    public void The_baseline_must_match_hash_and_image()
    {
        var tasks = Path.Join(root, "tasks");
        var directory = BenchTaskFolder.Create(tasks);
        var task = BenchTask.Load(directory, "dev", [])!;

        Assert.Equal("baseline.json fehlt.", BenchPlan.CheckBaseline(task));

        File.WriteAllText(task.Baseline, "kein json");
        Assert.Equal("baseline.json ist ungültig.", BenchPlan.CheckBaseline(task));

        File.WriteAllText(task.Baseline, new Validation.Baseline(task.Hash(), "werkbank/sandbox-python:2", "x", 1, [], ["a::b"]).ToJson());
        Assert.Equal("baseline.json wurde mit werkbank/sandbox-python:2 validiert, jetzt gilt werkbank/sandbox-python:3.", BenchPlan.CheckBaseline(task));

        File.WriteAllText(task.Baseline, new Validation.Baseline(task.Hash(), task.Meta.Image(), "x", 1, [], ["a::b"]).ToJson());
        Assert.Null(BenchPlan.CheckBaseline(task));
    }
}
