using Werkbank.Bench.Tasks;
using Werkbank.Tests.Shared;

namespace Werkbank.Bench.Tests;

public sealed class BenchTaskTests : IDisposable
{
    private readonly string root = Path.Join(Path.GetTempPath(), "werkbank-bench-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string directory;

    public BenchTaskTests()
    {
        directory = BenchTaskFolder.Create(root);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private List<string> Load(out BenchTask? task)
    {
        var errors = new List<string>();
        task = BenchTask.Load(directory, "dev", errors);
        return errors;
    }

    [Fact]
    public void A_complete_task_loads_with_its_meta_data()
    {
        var errors = Load(out var task);

        Assert.Empty(errors);
        Assert.NotNull(task);
        Assert.Equal(BenchTaskFolder.Id, task.Id);
        Assert.Equal("python", task.Meta.Language);
        Assert.Equal("werkbank/sandbox-python:3", task.Meta.Image());
        Assert.Equal(["test_*.py"], task.Meta.Protected);
        Assert.Equal(120, task.Meta.TestTimeoutSeconds);
        Assert.Equal([directory], BenchTask.Find(root, "dev"));
        Assert.Empty(BenchTask.Find(root, "test"));
    }

    [Theory]
    [InlineData("meta.json", "meta.json fehlt.")]
    [InlineData("task.md", "task.md fehlt oder ist leer.")]
    [InlineData("hidden_tests", "hidden_tests/ fehlt oder ist leer.")]
    [InlineData("repo", "repo/ fehlt oder ist leer.")]
    [InlineData("reference", "reference/solution.patch fehlt oder ist leer.")]
    public void A_missing_part_is_an_error(string part, string expected)
    {
        var path = Path.Join(directory, part);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
        else
        {
            Directory.Delete(path, recursive: true);
        }

        var errors = Load(out var task);

        Assert.Null(task);
        Assert.Contains(expected, errors);
    }

    [Theory]
    [InlineData("\"language\": \"python\"", "\"language\": \"rust\"", "language \"rust\" ist unbekannt")]
    [InlineData("\"category\": \"bugfix\"", "\"category\": \"typo\"", "category \"typo\" ist unbekannt")]
    [InlineData("--junitxml={results}/junit.xml", "", "test_command muss {results} enthalten")]
    [InlineData("\"max_turns\": 10", "\"max_turns\": 0", "müssen grösser als 0 sein")]
    [InlineData("\"test_timeout_seconds\": 120", "\"test_timeout_seconds\": 601", "höchstens 600")]
    [InlineData("\"max_turns\": 10", "\"max_turns\": 10, \"image\": \"x\"", "meta.json ist ungültig")]
    [InlineData("\"id\": \"py-fixture-add\"", "\"id\": \"other\"", "passt nicht zum Ordner")]
    [InlineData("\"max_turns\": 10,", "", "meta.json ist ungültig")]
    public void Invalid_meta_data_is_an_error(string replace, string with, string expected)
    {
        var meta = BenchTaskFolder.Meta.Replace(replace, with, StringComparison.Ordinal);
        Assert.NotEqual(BenchTaskFolder.Meta, meta);
        BenchTaskFolder.Write(directory, "meta.json", meta);

        var errors = Load(out var task);

        Assert.Null(task);
        Assert.Contains(errors, error => error.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void A_protected_pattern_without_a_match_is_only_a_warning()
    {
        BenchTaskFolder.Write(directory, "meta.json", BenchTaskFolder.Meta.Replace("[\"test_*.py\"]", "[\"test_*.py\", \"**/conftest.py\"]", StringComparison.Ordinal));
        var errors = new List<string>();
        var warnings = new List<string>();

        var task = BenchTask.Load(directory, "dev", errors, warnings);

        Assert.NotNull(task);
        Assert.Empty(errors);
        Assert.Equal(["meta.json: protected \"**/conftest.py\" passt auf keine Datei im Repo."], warnings);
    }

    [Fact]
    public void A_hidden_test_must_not_overwrite_a_repo_file()
    {
        BenchTaskFolder.Write(directory, "hidden_tests/test_calc.py", BenchTaskFolder.HiddenTest);

        var errors = Load(out _);

        Assert.Contains("hidden_tests/test_calc.py würde eine Datei im Repo überschreiben.", errors);
    }

    [Theory]
    [InlineData(".git/config")]
    [InlineData(".werkbank/x")]
    public void The_repo_must_not_contain_git_or_werkbank(string file)
    {
        BenchTaskFolder.Write(directory, "repo/" + file, "x");

        var errors = Load(out _);

        Assert.Contains("repo/ darf weder .git noch .werkbank enthalten.", errors);
    }

    [Fact]
    public void The_reference_must_not_change_a_protected_file()
    {
        BenchTaskFolder.Write(directory, "reference/solution.patch", BenchTaskFolder.Patch + "diff --git a/test_calc.py b/test_calc.py\n--- a/test_calc.py\n+++ b/test_calc.py\n@@ -1 +1 @@\n-x\n+y\n");

        var errors = Load(out _);

        Assert.Contains("reference/solution.patch ändert die geschützte Datei test_calc.py.", errors);
    }

    [Fact]
    public void The_reference_must_not_change_a_hidden_test()
    {
        BenchTaskFolder.Write(directory, "meta.json", BenchTaskFolder.Meta.Replace("[\"test_*.py\"]", "[\"test_calc.py\"]", StringComparison.Ordinal));
        BenchTaskFolder.Write(directory, "reference/solution.patch", BenchTaskFolder.Patch + "diff --git a/test_hidden.py b/test_hidden.py\n--- /dev/null\n+++ b/test_hidden.py\n@@ -0,0 +1 @@\n+x\n");

        var errors = Load(out _);

        Assert.Contains("reference/solution.patch ändert den versteckten Test test_hidden.py.", errors);
    }

    [Fact]
    public void A_patch_without_files_is_an_error()
    {
        BenchTaskFolder.Write(directory, "reference/solution.patch", "nothing here\n");

        var errors = Load(out _);

        Assert.Contains("reference/solution.patch ändert keine Datei.", errors);
    }

    [Fact]
    public void Patch_paths_come_from_the_file_headers()
    {
        var patch = "diff --git a/src/a.py b/src/a.py\n--- a/src/a.py\n+++ b/src/a.py\n@@ -1 +1 @@\n-x\n+y\n" +
            "--- /dev/null\n+++ b/new.py\t2026-12-04\n@@ -0,0 +1 @@\n+z\r\n";

        Assert.Equal(["new.py", "src/a.py"], BenchTask.PatchPaths(patch));
    }

    [Fact]
    public void The_hash_covers_every_file_but_the_baseline()
    {
        Load(out var task);
        var hash = task!.Hash();

        File.WriteAllText(task.Baseline, "{}");
        Assert.Equal(hash, task.Hash());
        Assert.StartsWith("sha256:", hash, StringComparison.Ordinal);

        BenchTaskFolder.Write(directory, "hidden_tests/test_hidden.py", BenchTaskFolder.HiddenTest + "\n");
        Assert.NotEqual(hash, task.Hash());
    }
}
