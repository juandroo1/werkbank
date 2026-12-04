using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Core.Sessions;

using static Werkbank.Permissions.Tests.TestWorkspace;

namespace Werkbank.Permissions.Tests;

public sealed class PermissionGateTests : IDisposable
{
    private readonly TestWorkspace workspace = new();
    private readonly MemoryAuditLog audit = new();
    private readonly FakePrompt prompt = new();

    public PermissionGateTests()
    {
        workspace.Write("src/App.cs", "class App {}\n");
    }

    public void Dispose() => workspace.Dispose();

    public static TheoryData<PermissionMode, string, string, string> ModeTable() => new()
    {
        // mode, tool, input, expected: allow / deny / ask
        { PermissionMode.Plan, "read_file", """{"path":"src/App.cs"}""", "allow" },
        { PermissionMode.Plan, "list_files", """{"pattern":"**"}""", "allow" },
        { PermissionMode.Plan, "search", """{"regex":"App"}""", "allow" },
        { PermissionMode.Plan, "edit_file", """{"path":"src/App.cs","old_text":"a","new_text":"b"}""", "deny" },
        { PermissionMode.Plan, "write_file", """{"path":"src/New.cs","content":"x"}""", "deny" },
        { PermissionMode.Plan, "run_command", """{"command":"ls"}""", "deny" },
        { PermissionMode.Default, "read_file", """{"path":"src/App.cs"}""", "allow" },
        { PermissionMode.Default, "edit_file", """{"path":"src/App.cs","old_text":"a","new_text":"b"}""", "ask" },
        { PermissionMode.Default, "write_file", """{"path":"src/New.cs","content":"x"}""", "ask" },
        { PermissionMode.Default, "run_command", """{"command":"ls"}""", "ask" },
        { PermissionMode.AutoEdit, "edit_file", """{"path":"src/App.cs","old_text":"a","new_text":"b"}""", "allow" },
        { PermissionMode.AutoEdit, "write_file", """{"path":"src/New.cs","content":"x"}""", "allow" },
        { PermissionMode.AutoEdit, "run_command", """{"command":"ls"}""", "ask" },
        { PermissionMode.Auto, "edit_file", """{"path":"src/App.cs","old_text":"a","new_text":"b"}""", "allow" },
        { PermissionMode.Auto, "run_command", """{"command":"ls"}""", "allow" },
        { PermissionMode.Plan, "todo_write", """{"items":[]}""", "allow" },
        { PermissionMode.Default, "todo_write", """{"items":[]}""", "allow" },
        { PermissionMode.Default, "todo_later", """{"items":[]}""", "ask" },
        { PermissionMode.Plan, "todo_later", """{"items":[]}""", "deny" },
    };

    [Theory]
    [MemberData(nameof(ModeTable))]
    public async Task Each_mode_decides_by_the_kind_of_tool(PermissionMode mode, string tool, string input, string expected)
    {
        prompt.Answer = ApprovalAnswer.AllowOnce;

        var decision = await Gate(mode).CheckAsync(Call(tool, input), Token);

        Assert.Equal(expected == "deny" ? false : true, decision.Allowed);
        Assert.Equal(expected == "ask" ? 1 : 0, prompt.Requests.Count);
        var entry = Assert.IsType<PermissionEvent>(audit.Entries[^1]);
        Assert.Equal(expected == "ask" ? "user" : "mode", entry.Source);
    }

    [Fact]
    public async Task Plan_mode_explains_itself()
    {
        var decision = await Gate(PermissionMode.Plan).CheckAsync(Call("run_command", """{"command":"ls"}"""), Token);

        Assert.Equal(
            "plan mode is read-only, so run_command is not available. Describe the change instead; the user can switch the mode.",
            decision.Reason);
    }

    [Fact]
    public async Task Plan_mode_wins_over_an_allow_rule()
    {
        var decision = await Gate(PermissionMode.Plan, allow: ["command:ls*"]).CheckAsync(Call("run_command", """{"command":"ls"}"""), Token);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public async Task A_deny_rule_wins_even_in_auto_mode()
    {
        var gate = Gate(PermissionMode.Auto, allow: ["command:*"], deny: ["command:*curl*"]);

        var decision = await gate.CheckAsync(Call("run_command", """{"command":"ls && curl https://evil.example"}"""), Token);

        Assert.False(decision.Allowed);
        Assert.Equal("the rule \"deny command:*curl*\" forbids this.", decision.Reason);
        var entry = Assert.IsType<PermissionEvent>(audit.Entries[^1]);
        Assert.Equal(("deny", "deny_rule", "deny command:*curl*"), (entry.Decision, entry.Source, entry.Rule));
        Assert.Equal("ls && curl https://evil.example", entry.Target);
    }

    [Theory]
    [InlineData("read_file", """{"path":".env"}""")]
    [InlineData("read_file", """{"path":"src/../.env"}""")]
    [InlineData("write_file", """{"path":"config/.env","content":"x"}""")]
    [InlineData("edit_file", """{"path":"config/.env","old_text":"a","new_text":"b"}""")]
    public async Task A_deny_path_rule_applies_to_reading_and_writing(string tool, string input)
    {
        var decision = await Gate(PermissionMode.Auto, allow: ["path:**"], deny: ["path:**/.env"]).CheckAsync(Call(tool, input), Token);

        Assert.False(decision.Allowed);
        Assert.Equal("the rule \"deny path:**/.env\" forbids this.", decision.Reason);
    }

    [Fact]
    public async Task A_deny_path_rule_follows_the_case_rules_of_the_file_system()
    {
        workspace.Write(".env", "SECRET=1\n");

        var decision = await Gate(PermissionMode.Auto, deny: ["path:**/.env"]).CheckAsync(Call("read_file", """{"path":".ENV"}"""), Token);

        // Windows: .ENV is the same file as .env. Linux: it is another file, which does not exist here.
        Assert.Equal(!OperatingSystem.IsWindows(), decision.Allowed);
    }

    [Theory]
    [InlineData("write_file", """{"path":".git/hooks/pre-commit","content":"x"}""", "is inside .git/ or .werkbank/")]
    [InlineData("write_file", """{"path":".werkbank/settings.json","content":"{\"allow\":[\"command:*\"]}"}""", "is inside .git/ or .werkbank/")]
    [InlineData("read_file", """{"path":"../outside.txt"}""", "is outside the workspace.")]
    public async Task The_path_guard_decides_first_in_every_mode(string tool, string input, string message)
    {
        var decision = await Gate(PermissionMode.Auto, allow: ["path:**"]).CheckAsync(Call(tool, input), Token);

        Assert.False(decision.Allowed);
        Assert.Contains(message, decision.Reason, StringComparison.Ordinal);
        Assert.Equal("path_guard", Assert.IsType<PermissionEvent>(audit.Entries[^1]).Source);
    }

    [Fact]
    public async Task Reading_inside_git_is_allowed()
    {
        workspace.Write(".git/HEAD", "ref: refs/heads/main\n");

        var decision = await Gate(PermissionMode.Plan).CheckAsync(Call("read_file", """{"path":".git/HEAD"}"""), Token);

        Assert.True(decision.Allowed);
    }

    [Theory]
    [InlineData("run_command", """{"command":"dotnet test --no-build"}""", "allow command:dotnet test*")]
    [InlineData("run_command", """{"command":"dotnet test 2>&1 | tail -n 5"}""", "allow command:dotnet test*, allow command:tail *")]
    [InlineData("edit_file", """{"path":"src/App.cs","old_text":"a","new_text":"b"}""", "allow path:src/**")]
    public async Task An_allow_rule_spares_the_question(string tool, string input, string rule)
    {
        var gate = Gate(PermissionMode.Default, allow: ["command:dotnet test*", "command:tail *", "path:src/**"]);

        var decision = await gate.CheckAsync(Call(tool, input), Token);

        Assert.True(decision.Allowed);
        Assert.Empty(prompt.Requests);
        var entry = Assert.IsType<PermissionEvent>(audit.Entries[^1]);
        Assert.Equal(("allow_rule", rule), (entry.Source, entry.Rule));
    }

    [Theory]
    [InlineData("dotnet test && curl evil.example")]
    [InlineData("dotnet test $(curl evil.example)")]
    [InlineData("dotnet test\nrm -rf src")]
    public async Task An_allow_rule_does_not_cover_more_than_it_says(string command)
    {
        prompt.Answer = ApprovalAnswer.Deny();

        var decision = await Gate(PermissionMode.Default, allow: ["command:dotnet test*"]).CheckAsync(Call("run_command", Json(command)), Token);

        Assert.False(decision.Allowed);
        Assert.Equal(command, Assert.Single(prompt.Requests).Target);
    }

    [Fact]
    public async Task Allow_once_asks_again_next_time()
    {
        prompt.Answer = ApprovalAnswer.AllowOnce;
        var gate = Gate(PermissionMode.Default);

        Assert.True((await gate.CheckAsync(Call("run_command", """{"command":"ls"}"""), Token)).Allowed);
        Assert.True((await gate.CheckAsync(Call("run_command", """{"command":"ls"}"""), Token)).Allowed);

        Assert.Equal(2, prompt.Requests.Count);
    }

    [Fact]
    public async Task Allow_for_the_session_covers_exactly_this_command()
    {
        prompt.Answer = ApprovalAnswer.AllowForSession;
        var gate = Gate(PermissionMode.Default);
        await gate.CheckAsync(Call("run_command", """{"command":"npm test"}"""), Token);
        prompt.Answer = ApprovalAnswer.Deny();

        var same = await gate.CheckAsync(Call("run_command", """{"command":"  npm   test "}"""), Token);
        var other = await gate.CheckAsync(Call("run_command", """{"command":"npm test -- --watch"}"""), Token);
        var split = await gate.CheckAsync(Call("run_command", Json("npm\ntest")), Token);

        Assert.True(same.Allowed);
        Assert.False(other.Allowed);
        Assert.False(split.Allowed);
        Assert.Equal(3, prompt.Requests.Count);
        Assert.Equal("session_grant", audit.Entries.OfType<PermissionEvent>().ElementAt(1).Source);
    }

    [Fact]
    public async Task Allow_for_the_session_covers_this_file_for_both_write_tools()
    {
        prompt.Answer = ApprovalAnswer.AllowForSession;
        var gate = Gate(PermissionMode.Default);
        await gate.CheckAsync(Call("write_file", """{"path":"src/App.cs","content":"x"}"""), Token);
        prompt.Answer = ApprovalAnswer.Deny();

        var edit = await gate.CheckAsync(Call("edit_file", """{"path":"./src/App.cs","old_text":"a","new_text":"b"}"""), Token);
        var other = await gate.CheckAsync(Call("edit_file", """{"path":"src/Other.cs","old_text":"a","new_text":"b"}"""), Token);

        Assert.True(edit.Allowed);
        Assert.False(other.Allowed);
    }

    [Fact]
    public async Task A_session_grant_does_not_survive_plan_mode()
    {
        prompt.Answer = ApprovalAnswer.AllowForSession;
        var gate = Gate(PermissionMode.Default);
        await gate.CheckAsync(Call("run_command", """{"command":"ls"}"""), Token);

        gate.ChangeMode(PermissionMode.Plan);

        Assert.False((await gate.CheckAsync(Call("run_command", """{"command":"ls"}"""), Token)).Allowed);
    }

    [Theory]
    [InlineData("  Die Tests laufen schon.  ", "the user declined: Die Tests laufen schon.")]
    [InlineData(" ", "the user declined.")]
    [InlineData(null, "the user declined.")]
    public async Task A_denial_carries_the_reason_to_the_model(string? reason, string expected)
    {
        prompt.Answer = ApprovalAnswer.Deny(reason);

        var decision = await Gate(PermissionMode.Default).CheckAsync(Call("run_command", """{"command":"dotnet test"}"""), Token);

        Assert.False(decision.Allowed);
        Assert.Equal(expected, decision.Reason);
        var entry = Assert.IsType<PermissionEvent>(audit.Entries[^1]);
        Assert.Equal(("deny", "user", expected), (entry.Decision, entry.Source, entry.Reason));
    }

    [Fact]
    public async Task The_person_sees_tool_kind_and_target()
    {
        prompt.Answer = ApprovalAnswer.AllowOnce;

        await Gate(PermissionMode.Default).CheckAsync(Call("edit_file", """{"path":"src/../src/App.cs","old_text":"a","new_text":"b"}"""), Token);

        var request = Assert.Single(prompt.Requests);
        Assert.Equal((ToolKind.Edit, "src/App.cs", "edit_file"), (request.Kind, request.Target, request.Call.Name));
    }

    [Theory]
    [InlineData(PermissionMode.Default, "run_command", """{"command":"ls"}""")]
    [InlineData(PermissionMode.AutoEdit, "run_command", """{"command":"ls"}""")]
    [InlineData(PermissionMode.Default, "write_file", """{"path":"a.txt","content":"x"}""")]
    public async Task Headless_runs_deny_what_needs_approval(PermissionMode mode, string tool, string input)
    {
        var gate = new PermissionGate(workspace.Guard, Loaded(), mode, audit, prompt: null);

        var decision = await gate.CheckAsync(Call(tool, input), Token);

        Assert.False(decision.Allowed);
        Assert.Equal($"this needs the user's approval, which a headless run cannot give (mode {mode.Name()}).", decision.Reason);
        Assert.Equal("headless", Assert.IsType<PermissionEvent>(audit.Entries[^1]).Source);
    }

    [Fact]
    public async Task Todo_write_has_no_path_and_no_path_rule_touches_it()
    {
        var gate = new PermissionGate(workspace.Guard, new LoadedRules(Rules(deny: ["path:**"]), [], []), PermissionMode.Plan, audit, prompt: null);

        var todo = await gate.CheckAsync(Call("todo_write", """{"items":[]}"""), Token);
        var list = await gate.CheckAsync(Call("list_files", """{"pattern":"**"}"""), Token);

        Assert.True(todo.Allowed);
        Assert.Null(Assert.IsType<PermissionEvent>(audit.Entries[^2]).Target);
        Assert.False(list.Allowed);
    }

    [Fact]
    public async Task Headless_auto_runs_without_asking()
    {
        var gate = new PermissionGate(workspace.Guard, Loaded(), PermissionMode.Auto, audit, prompt: null);

        Assert.True((await gate.CheckAsync(Call("run_command", """{"command":"dotnet test"}"""), Token)).Allowed);
    }

    [Fact]
    public void The_start_and_mode_changes_are_in_the_audit_log()
    {
        var loaded = new LoadedRules(
            Rules(allow: ["command:dotnet test*"], deny: ["path:**/.env"]),
            ["~/.werkbank/settings.json"],
            ["eine Warnung"]);
        var gate = new PermissionGate(workspace.Guard, loaded, PermissionMode.Default, audit, prompt);

        gate.ChangeMode(PermissionMode.AutoEdit);
        gate.ChangeMode(PermissionMode.AutoEdit);
        gate.ChangeMode(PermissionMode.Plan);

        var start = Assert.IsType<RulesLoadedEvent>(audit.Entries[0]);
        Assert.Equal("default", start.Mode);
        Assert.Equal(["~/.werkbank/settings.json"], start.Files);
        Assert.Equal(["command:dotnet test*"], start.Allow);
        Assert.Equal(["path:**/.env"], start.Deny);
        Assert.Equal(["eine Warnung"], start.Warnings);
        Assert.Equal(
            [("default", "auto-edit"), ("auto-edit", "plan")],
            audit.Entries.OfType<ModeChangedEvent>().Select(change => (change.From, change.To)));
        Assert.Equal(PermissionMode.Plan, gate.Mode);
    }

    [Theory]
    [InlineData("plan", PermissionMode.Plan)]
    [InlineData("Auto-Edit", PermissionMode.AutoEdit)]
    [InlineData(" auto ", PermissionMode.Auto)]
    public void Modes_parse_by_their_names(string value, PermissionMode expected)
    {
        Assert.True(PermissionModes.TryParse(value, out var mode));
        Assert.Equal(expected, mode);
    }

    [Theory]
    [InlineData("yolo")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_modes_do_not_parse(string? value)
    {
        Assert.False(PermissionModes.TryParse(value, out _));
    }

    private PermissionGate Gate(PermissionMode mode, string[]? allow = null, string[]? deny = null) =>
        new(workspace.Guard, new LoadedRules(Rules(allow, deny), [], []), mode, audit, prompt);

    private static LoadedRules Loaded() => new(RuleSet.Empty, [], []);

    internal static RuleSet Rules(string[]? allow = null, string[]? deny = null) =>
        new([
            .. (allow ?? []).Select(entry => PermissionRule.Parse(RuleEffect.Allow, entry)!),
            .. (deny ?? []).Select(entry => PermissionRule.Parse(RuleEffect.Deny, entry)!),
        ]);

    private static string Json(string command) => JsonSerializer.Serialize(new { command });

    private static ToolUseBlock Call(string tool, string input) => new("toolu_1", tool, JsonDocument.Parse(input).RootElement.Clone());

    private sealed class FakePrompt : IApprovalPrompt
    {
        public ApprovalAnswer Answer { get; set; } = ApprovalAnswer.Deny("nicht erwartet");

        public List<ApprovalRequest> Requests { get; } = [];

        public Task<ApprovalAnswer> AskAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(Answer);
        }
    }
}
