using System.Globalization;
using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Files;

namespace Werkbank.Sandbox;

/// <summary>Learns about the output of a command while it runs, for the terminal UI (spec AK-1.2, task 3.2).</summary>
public interface ICommandOutputObserver
{
    void CommandOutput(string chunk);
}

/// <summary>
/// <c>run_command</c> (spec AK-3.1, AK-3.2): a shell command in the sandbox of the session, never on the host. A non-zero
/// exit code is a normal result the model reads; a timeout, a too large workspace or a broken sandbox are tool errors.
/// </summary>
public sealed class RunCommandTool(ISandbox sandbox, ICommandOutputObserver? observer = null) : ITool
{
    public ToolDefinition Definition { get; } = new(
        "run_command",
        ToolPrompts.Description("run_command"),
        JsonDocument.Parse("""
            {
              "type": "object",
              "properties": {
                "command": { "type": "string" },
                "timeout_s": { "type": "integer" }
              },
              "required": ["command"],
              "additionalProperties": false
            }
            """).RootElement.Clone());

    public async Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var command = input.GetProperty("command").GetString()!;
        var timeout = SandboxOptions.DefaultTimeout;
        if (input.TryGetProperty("timeout_s", out var seconds))
        {
            var value = seconds.GetInt64();
            if (value < 1 || value > SandboxOptions.MaxTimeout.TotalSeconds)
            {
                return ToolOutcome.Error("timeout_s must be between 1 and 600.");
            }

            timeout = TimeSpan.FromSeconds(value);
        }

        CommandResult result;
        try
        {
            result = await sandbox.RunAsync(command, timeout, observer is null ? null : observer.CommandOutput, cancellationToken);
        }
        catch (SandboxException exception)
        {
            return ToolOutcome.Error($"The sandbox failed: {exception.Message}");
        }

        var output = result.Output.TrimEnd('\n');
        if (output.Length == 0)
        {
            output = "(no output)";
        }

        return result.Status switch
        {
            CommandStatus.TimedOut => ToolOutcome.Error(
                string.Create(CultureInfo.InvariantCulture, $"Timed out after {timeout.TotalSeconds:0} s; all processes of the command were stopped. Output so far:\n{output}")),
            CommandStatus.WorkspaceTooLarge => ToolOutcome.Error(
                $"Stopped: the workspace grew beyond the limit of {WorkspaceSize.Format(sandbox.Options.WorkspaceLimit)} ({WorkspaceSize.Format(result.WorkspaceBytes ?? 0)} now). "
                + "All processes of the command were stopped; delete files that are not needed."),
            _ => ToolOutcome.Success(
                result.ExitCode == 137
                    ? $"Exit code: 137 (killed, for example by the memory limit of 2 GB)\n{output}"
                    : string.Create(CultureInfo.InvariantCulture, $"Exit code: {result.ExitCode}\n{output}")),
        };
    }
}
