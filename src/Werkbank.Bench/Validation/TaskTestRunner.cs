using System.Globalization;

using Werkbank.Bench.Tasks;
using Werkbank.Sandbox;
using Werkbank.Tools.Paths;

namespace Werkbank.Bench.Validation;

/// <summary>The states of a task that <c>bench validate</c> tests.</summary>
public enum TaskState
{
    /// <summary>The repo as it is.</summary>
    Start,

    /// <summary>The repo with the hidden tests.</summary>
    StartWithHidden,

    /// <summary>The repo with the reference solution.</summary>
    Reference,

    /// <summary>The repo with the reference solution and the hidden tests.</summary>
    ReferenceWithHidden,
}

/// <summary>One test run: exit code and the tests from the JUnit files, or the problem that stopped it.</summary>
/// <param name="Problem">Timeout, a patch that does not apply, unreadable results; null if the tests ran.</param>
public sealed record TestRun(int ExitCode, IReadOnlyDictionary<string, TestStatus> Tests, string? Problem = null, string Output = "");

/// <summary>Runs the tests of a task in a given state.</summary>
public interface ITaskTestRunner
{
    Task<TestRun> RunAsync(BenchTask task, TaskState state, CancellationToken cancellationToken);
}

/// <summary>
/// Runs the tests in a fresh copy of the repo and a fresh sandbox without network (plan.md, section 8). The
/// reference patch is applied with git in the sandbox; the JUnit files are read through the PathGuard, as a model
/// may leave a link in the workspace (task 4.2).
/// </summary>
/// <param name="startSandbox">Starts a sandbox for a workspace; never with network.</param>
public sealed class SandboxTaskTestRunner(Func<string, SandboxOptions, CancellationToken, Task<ISandbox>> startSandbox, string workRoot) : ITaskTestRunner
{
    /// <summary>The workspace directory for the patch and the results.</summary>
    public const string BenchDirectory = ".werkbank/bench";

    public const string ResultsDirectory = BenchDirectory + "/results";

    public async Task<TestRun> RunAsync(BenchTask task, TaskState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);

        var work = Path.Join(workRoot, $"{task.Id}-{state}-{Guid.NewGuid():N}");
        try
        {
            Copy(task.Repo, work);
            if (state is TaskState.StartWithHidden or TaskState.ReferenceWithHidden)
            {
                Copy(task.HiddenTests, work);
            }

            var reference = state is TaskState.Reference or TaskState.ReferenceWithHidden;
            if (reference)
            {
                Directory.CreateDirectory(Path.Join(work, BenchDirectory));
                File.Copy(task.Patch, Path.Join(work, BenchDirectory, "solution.patch"));
            }

            var sandbox = await startSandbox(work, new SandboxOptions { Image = task.Meta.Image() }, cancellationToken);
            try
            {
                return await RunInAsync(sandbox, work, task, reference, cancellationToken);
            }
            finally
            {
                if (sandbox is IAsyncDisposable disposable)
                {
                    await disposable.DisposeAsync();
                }
            }
        }
        finally
        {
            Delete(work);
        }
    }

    private static async Task<TestRun> RunInAsync(ISandbox sandbox, string work, BenchTask task, bool reference, CancellationToken cancellationToken)
    {
        if (reference)
        {
            var apply = await sandbox.GitAsync(["apply", $"{BenchDirectory}/solution.patch"], cancellationToken);
            if (apply.ExitCode != 0)
            {
                return new TestRun(apply.ExitCode, new Dictionary<string, TestStatus>(), "Die Referenzlösung lässt sich nicht anwenden.", apply.Stdout + apply.Stderr);
            }
        }

        return await RunTestsAsync(sandbox, work, task.Meta, cancellationToken);
    }

    /// <summary>
    /// Runs the test command of a task in a sandbox and reads its JUnit files. The sandbox empties the results directory
    /// first, so files a model left there do not count; the host reads the results through the PathGuard.
    /// </summary>
    public static async Task<TestRun> RunTestsAsync(ISandbox sandbox, string workspace, TaskMeta meta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sandbox);
        ArgumentNullException.ThrowIfNull(meta);

        var results = $"{PathGuard.SandboxRoot}/{ResultsDirectory}";
        var command = $"rm -rf {results} && mkdir -p {results} && ({meta.TestCommand.Replace(TaskMeta.ResultsPlaceholder, results, StringComparison.Ordinal)})";
        var result = await sandbox.RunAsync(command, TimeSpan.FromSeconds(meta.TestTimeoutSeconds), cancellationToken: cancellationToken);
        if (result.Status == CommandStatus.TimedOut)
        {
            return new TestRun(result.ExitCode, new Dictionary<string, TestStatus>(), string.Create(CultureInfo.InvariantCulture, $"Zeitüberschreitung nach {meta.TestTimeoutSeconds} s."), result.Output);
        }

        if (result.Status != CommandStatus.Completed)
        {
            return new TestRun(result.ExitCode, new Dictionary<string, TestStatus>(), $"Der Testbefehl endete mit {result.Status}.", result.Output);
        }

        try
        {
            return new TestRun(result.ExitCode, ReadResults(workspace), Output: result.Output);
        }
        catch (Exception exception) when (exception is FormatException or PathGuardException or IOException or UnauthorizedAccessException)
        {
            return new TestRun(result.ExitCode, new Dictionary<string, TestStatus>(), "Die Testergebnisse lassen sich nicht lesen: " + exception.Message, result.Output);
        }
    }

    /// <summary>All JUnit files in the results directory, through the PathGuard.</summary>
    public static IReadOnlyDictionary<string, TestStatus> ReadResults(string workspace)
    {
        var guard = new PathGuard(workspace);
        var directory = guard.Resolve(ResultsDirectory, PathAccess.Read);
        var tests = new Dictionary<string, TestStatus>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(directory.FullPath, "*.xml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using var opened = guard.OpenRead(Path.GetRelativePath(workspace, file).Replace('\\', '/'));
            using var reader = new StreamReader(opened.Stream);
            foreach (var (id, status) in JUnit.Parse(reader.ReadToEnd()))
            {
                tests[id] = tests.TryGetValue(id, out var earlier) && earlier == TestStatus.Failed ? TestStatus.Failed : status;
            }
        }

        return tests;
    }

    private static void Copy(string source, string target)
    {
        foreach (var file in BenchTask.Files(source))
        {
            var destination = Path.Join(target, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Join(source, file), destination, overwrite: true);
        }
    }

    /// <summary>Removes a work copy; build output and git objects may be read-only.</summary>
    private static void Delete(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        try
        {
            // Links are not followed: they could lead out of the copy.
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", options))
            {
                file.Attributes = FileAttributes.Normal;
            }

            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover copy in the work directory does no harm; the next run uses a new one.
        }
    }
}
