using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Sessions;
using Werkbank.Tools.Paths;

namespace Werkbank.Permissions;

/// <summary>A tool call the person is asked about (spec AK-4.3).</summary>
/// <param name="Target">The command, or the workspace-relative path; null if the call has none.</param>
public sealed record ApprovalRequest(ToolUseBlock Call, ToolKind Kind, string? Target);

public enum ApprovalChoice
{
    AllowOnce,
    AllowForSession,
    Deny,
}

/// <summary>The person's answer; a reason for a denial goes back to the model.</summary>
public sealed record ApprovalAnswer(ApprovalChoice Choice, string? Reason = null)
{
    public static ApprovalAnswer AllowOnce { get; } = new(ApprovalChoice.AllowOnce);

    public static ApprovalAnswer AllowForSession { get; } = new(ApprovalChoice.AllowForSession);

    public static ApprovalAnswer Deny(string? reason = null) => new(ApprovalChoice.Deny, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
}

/// <summary>Asks the person; the terminal UI implements it (task 3.2). Headless runs have none.</summary>
public interface IApprovalPrompt
{
    Task<ApprovalAnswer> AskAsync(ApprovalRequest request, CancellationToken cancellationToken);
}

/// <summary>Where the audit log goes (spec AK-4.4); the session's transcript, or a list in tests.</summary>
public interface IAuditLog
{
    void Write(TranscriptEvent entry);
}

/// <summary>The audit log in the transcript of the session.</summary>
public sealed class TranscriptAuditLog(TranscriptWriter writer) : IAuditLog
{
    public void Write(TranscriptEvent entry) => writer.Write(entry);
}

/// <summary>The audit log in memory.</summary>
public sealed class MemoryAuditLog : IAuditLog
{
    private readonly List<TranscriptEvent> entries = [];

    public IReadOnlyList<TranscriptEvent> Entries => entries;

    public void Write(TranscriptEvent entry) => entries.Add(entry);
}

/// <summary>
/// Decides about every tool call before it runs (spec AK-4.1 to AK-4.4), in the order of plan.md, section 7: path
/// guard and write protection, deny rule, plan mode, allow rule, session grants, mode, then the person or, headless,
/// a denial. Read tools are allowed in every mode unless a deny rule matches. Every decision goes to the audit log.
/// </summary>
public sealed class PermissionGate : IToolCallGate
{
    private readonly PathGuard guard;
    private readonly RuleSet rules;
    private readonly IAuditLog audit;
    private readonly IApprovalPrompt? prompt;
    private readonly HashSet<string> grants = new(StringComparer.Ordinal);

    /// <param name="prompt">Null for headless runs: what needs approval is denied.</param>
    public PermissionGate(PathGuard guard, LoadedRules rules, PermissionMode mode, IAuditLog audit, IApprovalPrompt? prompt = null)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(audit);

        this.guard = guard;
        this.rules = rules.Rules;
        this.audit = audit;
        this.prompt = prompt;
        Mode = mode;
        audit.Write(new RulesLoadedEvent
        {
            Mode = mode.Name(),
            Files = rules.Files,
            Allow = [.. rules.Rules.Allow.Select(rule => rule.Entry)],
            Deny = [.. rules.Rules.Deny.Select(rule => rule.Entry)],
            Warnings = rules.Warnings,
        });
    }

    public PermissionMode Mode { get; private set; }

    /// <summary>Switches the mode; the message to the model follows with task 2.7 (spec AK-4.1).</summary>
    public void ChangeMode(PermissionMode mode)
    {
        if (mode == Mode)
        {
            return;
        }

        audit.Write(new ModeChangedEvent { From = Mode.Name(), To = mode.Name() });
        Mode = mode;
    }

    public async Task<GateDecision> CheckAsync(ToolUseBlock call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);

        var kind = ToolKinds.Of(call.Name);
        string? target = null;
        string? path = null;
        var rawPath = Text(call.Input, "path");
        if (kind != ToolKind.Command && (rawPath is not null || ToolKinds.ListsWorkspace(call.Name)))
        {
            try
            {
                path = guard.Resolve(rawPath ?? ".", kind == ToolKind.Edit ? PathAccess.Write : PathAccess.Read).RelativePath;
                target = path;
            }
            catch (PathGuardException exception)
            {
                return Deny(call, rawPath, "path_guard", null, exception.Message);
            }

            if (rules.DenyForPath(path) is { } denied)
            {
                return Deny(call, target, "deny_rule", denied, $"the rule \"{denied}\" forbids this.");
            }
        }
        else if (Text(call.Input, "command") is { } command)
        {
            // The raw command: normalizing would turn line breaks, which separate commands, into spaces.
            target = command;
            if (rules.DenyForCommand(command) is { } denied)
            {
                return Deny(call, target, "deny_rule", denied, $"the rule \"{denied}\" forbids this.");
            }
        }

        if (kind == ToolKind.Read)
        {
            return Allow(call, target, "mode", null);
        }

        if (Mode == PermissionMode.Plan)
        {
            return Deny(call, target, "mode", null,
                $"plan mode is read-only, so {call.Name} is not available. Describe the change instead; the user can switch the mode.");
        }

        var allowedBy = kind switch
        {
            ToolKind.Edit when path is not null => rules.AllowForPath(path) is { } rule ? [rule] : null,
            ToolKind.Command when target is not null && call.Name == "run_command" => rules.AllowForCommand(target),
            _ => null,
        };
        if (allowedBy is { Count: > 0 })
        {
            return Allow(call, target, "allow_rule", string.Join(", ", allowedBy.Select(rule => rule.ToString())));
        }

        var grant = Grant(call.Name, kind, target);
        if (grant is not null && grants.Contains(grant))
        {
            return Allow(call, target, "session_grant", null);
        }

        if (Mode == PermissionMode.Auto || (Mode == PermissionMode.AutoEdit && kind == ToolKind.Edit))
        {
            return Allow(call, target, "mode", null);
        }

        if (prompt is null)
        {
            return Deny(call, target, "headless", null, $"this needs the user's approval, which a headless run cannot give (mode {Mode.Name()}).");
        }

        var answer = await prompt.AskAsync(new ApprovalRequest(call, kind, target), cancellationToken);
        switch (answer.Choice)
        {
            case ApprovalChoice.AllowOnce:
                return Allow(call, target, "user", null);
            case ApprovalChoice.AllowForSession:
                if (grant is not null)
                {
                    grants.Add(grant);
                }

                return Allow(call, target, "user", null, "allowed for this session");
            default:
                return Deny(call, target, "user", null, answer.Reason is null ? "the user declined." : $"the user declined: {answer.Reason}");
        }
    }

    /// <summary>What a session grant covers: exactly this command (spacing aside), or this one file (plan.md, section 11).</summary>
    private static string? Grant(string tool, ToolKind kind, string? target) => target is null ? null : kind switch
    {
        ToolKind.Edit => $"path:{target}",
        _ => $"{tool}:{CommandLine.Canonical(target)}",
    };

    private static string? Text(JsonElement input, string property) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private GateDecision Allow(ToolUseBlock call, string? target, string source, string? rule, string? reason = null)
    {
        Record(call, target, "allow", source, rule, reason);
        return GateDecision.Allow;
    }

    private GateDecision Deny(ToolUseBlock call, string? target, string source, PermissionRule? rule, string reason)
    {
        Record(call, target, "deny", source, rule?.ToString(), reason);
        return GateDecision.Deny(reason);
    }

    private void Record(ToolUseBlock call, string? target, string decision, string source, string? rule, string? reason) =>
        audit.Write(new PermissionEvent
        {
            ToolUseId = call.Id,
            Tool = call.Name,
            Target = target,
            Decision = decision,
            Source = source,
            Rule = rule,
            Reason = reason,
        });
}
