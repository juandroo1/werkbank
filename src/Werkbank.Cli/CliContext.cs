using Spectre.Console;

using Werkbank.Cli.Terminal;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Permissions;
using Werkbank.Sandbox;

namespace Werkbank.Cli;

/// <summary>Where the CLI gets its surroundings from; <c>Program</c> passes the real ones, tests fakes and replays.</summary>
public sealed record CliContext
{
    /// <summary>Receives the result of <c>doctor</c> and <c>record</c>.</summary>
    public required TextWriter Output { get; init; }

    /// <summary>Receives usage errors.</summary>
    public required TextWriter Error { get; init; }

    /// <summary>The terminal of the interactive session.</summary>
    public required IAnsiConsole Console { get; init; }

    /// <summary>Settings of plan.md, section 9.</summary>
    public required ConfigurationResult Configuration { get; init; }

    /// <summary>Starts docker and claude on the host.</summary>
    public required IProcessRunner Runner { get; init; }

    /// <summary>Where transcripts are stored.</summary>
    public required SessionStore Sessions { get; init; }

    /// <summary>Receives every Ctrl+C from <c>Program</c>.</summary>
    public Interrupts Interrupts { get; init; } = new();

    /// <summary>The user file of the permission rules; null for none.</summary>
    public string? UserRulesFile { get; init; } = RuleFiles.DefaultUserFile;

    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Creates the model client; by default the configured backend.</summary>
    public Func<WerkbankSettings, IModelClient>? ModelFactory { get; init; }

    /// <summary>Starts the sandbox of a session; by default a Docker container after removing orphaned ones.</summary>
    public Func<SandboxStart, CancellationToken, Task<ISandbox>>? SandboxFactory { get; init; }

    public IModelClient CreateModel(WerkbankSettings settings) =>
        ModelFactory is { } factory ? factory(settings) : ModelClientFactory.Create(settings, Runner);

    public async Task<ISandbox> StartSandboxAsync(SandboxStart start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (SandboxFactory is { } factory)
        {
            return await factory(start, cancellationToken);
        }

        var manager = new SandboxManager(Runner);
        await manager.CleanupOrphansAsync(cancellationToken);
        return await manager.StartAsync(start.SessionId, start.Workspace, start.Options, cancellationToken);
    }
}

/// <summary>What the sandbox of a session needs.</summary>
public sealed record SandboxStart(string SessionId, string Workspace, SandboxOptions Options);
