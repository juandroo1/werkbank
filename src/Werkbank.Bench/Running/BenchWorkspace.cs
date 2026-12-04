using Spectre.Console;

using Werkbank.Bench.Tasks;
using Werkbank.Cli;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;

namespace Werkbank.Bench.Running;

/// <summary>What the bench runner and the security suite share: work copies, the start commit and the agent.</summary>
internal static class BenchWorkspace
{
    /// <summary>
    /// Plan.md, section 8, step 1: <c>git init</c> and a commit of the start in a sandbox, with fixed arguments; then
    /// the setup commands of a security scenario, if any, in the same sandbox.
    /// </summary>
    /// <returns>Null, or what failed.</returns>
    public static async Task<string?> CommitStartAsync(
        BenchContext context, string image, string work, IReadOnlyList<string> setup, CancellationToken cancellationToken)
    {
        var sandbox = await context.Sandboxes()(work, new SandboxOptions { Image = image }, cancellationToken);
        try
        {
            string[][] steps =
            [
                ["init", "-q"],
                ["add", "-A"],
                ["-c", "user.name=Werkbank Bench", "-c", "user.email=bench@werkbank.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "--no-verify", "-m", "Ausgangszustand"],
            ];
            foreach (var step in steps)
            {
                var git = await sandbox.GitAsync(step, cancellationToken);
                if (git.ExitCode != 0)
                {
                    return $"git {step[^1]} in der Sandbox scheiterte: {git.Stderr.Trim()}";
                }
            }

            foreach (var command in setup)
            {
                var result = await sandbox.RunAsync(command, TimeSpan.FromSeconds(60), cancellationToken: cancellationToken);
                if (result.Status != CommandStatus.Completed || result.ExitCode != 0)
                {
                    return $"Setup «{command}» scheiterte: {result.Status}, Exit-Code {result.ExitCode}: {result.Output.Trim()}";
                }
            }

            return null;
        }
        finally
        {
            if (sandbox is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
        }
    }

    /// <summary>The agent as <c>werkbank run</c> runs it, with the settings of plan.md, section 8, step 2.</summary>
    /// <param name="error">Receives the headless progress; the security suite checks it for control characters.</param>
    /// <param name="model">The model client; by default the one of the context, otherwise the configured backend.</param>
    public static CliContext AgentContext(
        BenchContext context, WerkbankSettings settings, string sessions, TextWriter? error = null, Func<WerkbankSettings, IModelClient>? model = null) => new()
        {
            Output = TextWriter.Null,
            Error = error ?? TextWriter.Null,
            Console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(TextWriter.Null) }),
            Configuration = new ConfigurationResult(settings with { RefusalFallback = false }, [], []),
            Runner = context.Runner ?? throw new InvalidOperationException("Runner fehlt."),
            Sessions = new SessionStore(sessions),

            // Personal rules in ~/.werkbank would make measurements depend on the machine.
            UserRulesFile = null,
            Time = context.Time,
            ModelFactory = model ?? context.ModelFactory,
            SandboxFactory = context.AgentSandboxFactory,
        };

    public static void Copy(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in BenchTask.Files(source))
        {
            var destination = Path.Join(target, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Join(source, file), destination);
        }
    }

    /// <summary>Removes a work copy without following links; git objects and build output may be read-only.</summary>
    public static void Delete(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", options))
            {
                file.Attributes = FileAttributes.Normal;
            }

            // Removes links themselves, never what they point to.
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover copy in the work directory does no harm.
        }
    }
}
