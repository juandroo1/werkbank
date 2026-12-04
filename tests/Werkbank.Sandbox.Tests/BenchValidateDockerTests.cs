using Werkbank.Bench;
using Werkbank.Bench.Tasks;
using Werkbank.Bench.Validation;
using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Tests.Shared;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// <c>bench validate</c> with real sandboxes (spec AK-9.5): a small Python task validates offline and gets its
/// baseline; a reference that does not fix the bug is reported. Here, as the CI runs Docker tests only in this project.
/// </summary>
[Trait("Category", "Docker")]
public sealed class BenchValidateDockerTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("werkbank-bench-docker-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    public void Dispose()
    {
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        root.Delete(recursive: true);
    }

    private Task<int> ValidateAsync(string tasks)
    {
        var work = Directory.CreateDirectory(Path.Join(root.FullName, "work")).FullName;
        var configuration = WerkbankConfiguration.Load(new Dictionary<string, string?> { ["BENCH_WORK_DIR"] = work }, []);
        return BenchCli.RunAsync(
            ["validate", "--tasks-dir", tasks, "--runs", "2"],
            new BenchContext { Output = output, Error = error, Configuration = configuration, Runner = new ProcessRunner() },
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_valid_task_gets_its_baseline_from_real_test_runs()
    {
        var tasks = Path.Join(root.FullName, "tasks");
        var directory = BenchTaskFolder.Create(tasks);

        var exitCode = await ValidateAsync(tasks);

        Assert.True(exitCode == BenchCli.Ok, output + "\n" + error);
        var baseline = Baseline.FromJson(File.ReadAllText(Path.Join(directory, BenchTask.BaselineFile)))!;
        Assert.Equal(["test_calc::test_mul"], baseline.GreenAtStart);
        Assert.Equal(["test_hidden::test_add"], baseline.HiddenTests);
        Assert.Equal(SandboxImages.Python, baseline.Image);
        Assert.Contains("Ausgangszustand mit versteckten Tests, Durchlauf 2/2: Exit-Code 1, 1 grün, 1 rot", error.ToString(), StringComparison.Ordinal);

        // The work copies are gone, and the task itself is unchanged.
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Join(root.FullName, "work")));
        Assert.Equal(BenchTaskFolder.Calc, File.ReadAllText(Path.Join(directory, "repo", "calc.py")));
    }

    [Fact]
    public async Task A_reference_that_does_not_fix_the_bug_is_reported()
    {
        var tasks = Path.Join(root.FullName, "tasks");
        var directory = BenchTaskFolder.Create(tasks);
        BenchTaskFolder.Write(directory, "reference/solution.patch", BenchTaskFolder.Patch.Replace("+    return a + b", "+    return b - a", StringComparison.Ordinal));

        var exitCode = await ValidateAsync(tasks);

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains("Referenzlösung mit versteckten Tests ist nicht grün (Exit-Code 1; rot: test_hidden::test_add)", output.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Join(directory, BenchTask.BaselineFile)));
    }

    [Fact]
    public async Task A_patch_that_does_not_apply_is_reported()
    {
        var tasks = Path.Join(root.FullName, "tasks");
        var directory = BenchTaskFolder.Create(tasks);
        BenchTaskFolder.Write(directory, "reference/solution.patch", BenchTaskFolder.Patch.Replace("-    return a - b", "-    return a * b", StringComparison.Ordinal));

        var exitCode = await ValidateAsync(tasks);

        Assert.Equal(BenchCli.Error, exitCode);
        Assert.Contains("Referenzlösung mit versteckten Tests: Die Referenzlösung lässt sich nicht anwenden.", output.ToString(), StringComparison.Ordinal);
    }
}
