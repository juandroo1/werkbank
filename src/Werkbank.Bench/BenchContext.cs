using Werkbank.Bench.Validation;
using Werkbank.Cli;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;

namespace Werkbank.Bench;

/// <summary>What the bench commands need from outside; tests pass their own.</summary>
public sealed class BenchContext
{
    public required TextWriter Output { get; init; }

    public required TextWriter Error { get; init; }

    public required ConfigurationResult Configuration { get; init; }

    /// <summary>Starts docker on the host; only the sandbox manager uses it.</summary>
    public IProcessRunner? Runner { get; init; }

    /// <summary>Runs the tests of a task for validate; by default in Docker sandboxes.</summary>
    public Func<WerkbankSettings, ITaskTestRunner>? TestRunnerFactory { get; init; }

    /// <summary>Starts the sandboxes for git and the tests; by default Docker containers without network.</summary>
    public Func<string, SandboxOptions, CancellationToken, Task<ISandbox>>? SandboxStarter { get; init; }

    /// <summary>Creates the model client of the agent; tests pass a replay client, by default the configured backend.</summary>
    public Func<WerkbankSettings, IModelClient>? ModelFactory { get; init; }

    /// <summary>Starts the sandbox of the agent; by default as <c>werkbank run</c> does.</summary>
    public Func<SandboxStart, CancellationToken, Task<ISandbox>>? AgentSandboxFactory { get; init; }

    public TimeProvider Time { get; init; } = TimeProvider.System;

    private Func<string, SandboxOptions, CancellationToken, Task<ISandbox>>? sandboxes;

    /// <summary>The work directory for the copies; as in .env.example by default bench/work, ignored by git.</summary>
    public static string WorkRoot(WerkbankSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var root = Path.GetFullPath(settings.BenchWorkDir is { Length: > 0 } configured ? configured : Path.Join("bench", "work"));
        Directory.CreateDirectory(root);
        return root;
    }

    internal ITaskTestRunner CreateTestRunner(WerkbankSettings settings) =>
        TestRunnerFactory is { } factory ? factory(settings) : new SandboxTaskTestRunner(Sandboxes(), WorkRoot(settings));

    /// <summary>Removes orphaned containers once, then starts sandboxes; bench sandboxes never get network (plan.md, section 6).</summary>
    internal Func<string, SandboxOptions, CancellationToken, Task<ISandbox>> Sandboxes()
    {
        if (SandboxStarter is { } starter)
        {
            return starter;
        }

        if (sandboxes is null)
        {
            var manager = new SandboxManager(Runner ?? throw new InvalidOperationException("Runner fehlt."));
            var cleaned = false;
            sandboxes = async (workspace, options, token) =>
            {
                if (!cleaned)
                {
                    await manager.CleanupOrphansAsync(token);
                    cleaned = true;
                }

                return await manager.StartAsync(SessionId.New(Time), workspace, options with { AllowNetwork = false }, token);
            };
        }

        return sandboxes;
    }
}
