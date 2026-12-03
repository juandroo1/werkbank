using Werkbank.Core.Processes;

namespace Werkbank.Core.Llm.ClaudeCode;

/// <summary>
/// Version check of the local Claude Code CLI for
/// <c>werkbank doctor</c>; the model client is <see cref="ClaudeCodeModelClient"/>.
/// </summary>
public sealed class ClaudeCodeCli(IProcessRunner runner, string executablePath)
{
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Version line of <c>claude --version</c>.</summary>
    /// <exception cref="HostExecutableNotFoundException">The CLI is not installed or not on the PATH.</exception>
    /// <exception cref="InvalidOperationException">The CLI exits with an error.</exception>
    public async Task<string> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(HostExecutable.Claude(executablePath), ["--version"], VersionTimeout, cancellationToken: cancellationToken);
        if (!result.Succeeded)
        {
            var detail = string.IsNullOrWhiteSpace(result.Stderr) ? $"Exit-Code {result.ExitCode}" : result.Stderr.Trim();
            throw new InvalidOperationException($"claude --version ist fehlgeschlagen: {detail}");
        }

        return result.Stdout.Trim();
    }
}
