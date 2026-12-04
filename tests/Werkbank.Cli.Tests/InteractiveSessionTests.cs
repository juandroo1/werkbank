using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Permissions;
using Werkbank.Sandbox;

using static Werkbank.Cli.Tests.SessionHarness;

namespace Werkbank.Cli.Tests;

public sealed class InteractiveSessionTests : IDisposable
{
    /// <summary>The first sentence of the network question; the rest wraps with the width of the console.</summary>
    private const string NetworkQuestion = "Netzwerk in der Sandbox erlauben?";

    private readonly SessionHarness session = new();

    public void Dispose() => session.Dispose();

    [Fact]
    public async Task A_file_is_written_after_approval_and_the_end_summarizes_the_changes()
    {
        session.NewSandbox = () => new FakeSandbox { Untracked = "notes.txt\n", DiffStat = " README.md | 2 +-\n 1 file changed\n" };
        var replay = session.Replay(
            ToolCall("toolu_1", "write_file", new { path = "notes.txt", content = "hallo\n" }),
            Answer("Fertig."));
        session.Type("Leg notes.txt an");
        session.Key(ConsoleKey.Enter);

        var exitCode = await session.StartAsync();

        Assert.Equal(ExitCodes.Ok, exitCode);
        Assert.Equal("hallo\n", File.ReadAllText(Path.Join(session.Workspace, "notes.txt")));
        var screen = session.Screen;
        Assert.Contains("Werkbank fragt: Datei ändern", screen, StringComparison.Ordinal);
        Assert.Contains("Neue Datei: notes.txt", screen, StringComparison.Ordinal);
        Assert.Contains("+hallo", screen, StringComparison.Ordinal);
        Assert.Contains("Fertig.", screen, StringComparison.Ordinal);
        Assert.Contains("Geänderte Dateien (git diff --stat):", screen, StringComparison.Ordinal);
        Assert.Contains(" README.md | 2 +-", screen, StringComparison.Ordinal);
        Assert.Contains("Neue Dateien:\n notes.txt", screen, StringComparison.Ordinal);
        var id = Assert.Single(session.SessionIds());
        Assert.Contains($"Fortsetzen mit: werkbank resume {id}", screen, StringComparison.Ordinal);
        Assert.Contains("Nichts wurde committet.", screen, StringComparison.Ordinal);

        var sandbox = Assert.Single(session.Sandboxes);
        Assert.True(sandbox.Disposed);
        Assert.Equal(["rev-parse --show-toplevel", "diff --stat --no-color --no-ext-diff --no-textconv", "ls-files --others --exclude-standard -z"], sandbox.Git);
        var start = Assert.Single(session.Starts);
        Assert.Equal((id, session.Workspace, false), (start.SessionId, start.Workspace, start.Options.AllowNetwork));
        Assert.Equal(2048L * 1024 * 1024, start.Options.WorkspaceLimit);

        Assert.Equal(ModeNotices.Text(PermissionMode.Default, headless: false), Text(replay.Requests[0].Messages[^1]));
        var saved = session.Store.Load(id);
        Assert.Equal(SandboxImages.ForWorkspace(session.Workspace), saved.Header.SandboxImage);
        Assert.Contains(saved.Audit, entry => entry is Core.Sessions.PermissionEvent { Decision: "allow", Source: "user" });
    }

    [Fact]
    public async Task Command_output_and_exit_code_appear_in_mode_auto()
    {
        session.Environment["WERKBANK_DEFAULT_MODE"] = "auto";
        session.NewSandbox = () => new FakeSandbox { Command = new CommandResult(CommandStatus.Completed, 3, "kaputt\n", TimeSpan.FromSeconds(1)) };
        session.Replay(ToolCall("toolu_1", "run_command", new { command = "make test" }), Answer("Der Test schlägt fehl."));
        session.Type("Teste");

        await session.StartAsync();

        Assert.Contains("▸ run_command make test\nkaputt\nExit-Code 3 · ", session.Screen, StringComparison.Ordinal);
        Assert.Equal(["make test"], session.Sandboxes[0].Commands);
        Assert.Contains("auto werkbank ›", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_git_directory_nothing_starts()
    {
        Directory.Delete(Path.Join(session.Workspace, ".git"));

        Assert.Equal(ExitCodes.Error, await session.StartAsync());

        Assert.Contains(InteractiveSession.NotAGitRepo, session.Screen, StringComparison.Ordinal);
        Assert.Empty(session.Starts);
    }

    [Fact]
    public async Task Git_in_the_sandbox_has_to_confirm_the_repo()
    {
        session.NewSandbox = () => new FakeSandbox { TopLevel = "" };
        session.Replay();

        Assert.Equal(ExitCodes.Error, await session.StartAsync());

        Assert.Contains(InteractiveSession.NotAGitRepo, session.Screen, StringComparison.Ordinal);
        Assert.True(Assert.Single(session.Sandboxes).Disposed);
        Assert.Empty(session.SessionIds());
    }

    [Fact]
    public async Task A_sandbox_that_does_not_start_is_reported()
    {
        session.Replay();
        session.NewSandbox = () => throw new SandboxException("docker run failed: no such image");

        Assert.Equal(ExitCodes.Error, await session.StartAsync());

        Assert.Contains("Die Sandbox liess sich nicht starten: docker run failed: no such image", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_workspace_is_required()
    {
        Assert.Equal(ExitCodes.Error, await session.RunAsync());

        Assert.Contains("Workspace angeben: werkbank --workspace <pfad>", session.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_configuration_stops_before_the_sandbox()
    {
        session.Environment["WERKBANK_EFFORT"] = "extreme";

        Assert.Equal(ExitCodes.Error, await session.StartAsync());

        Assert.Contains("WERKBANK_EFFORT", session.Error.ToString(), StringComparison.Ordinal);
        Assert.Empty(session.Starts);
    }

    [Fact]
    public async Task A_terminal_is_needed()
    {
        session.Console.Profile.Capabilities.Interactive = false;
        session.Replay();

        Assert.Equal(ExitCodes.Error, await session.StartAsync());

        Assert.Contains("Die interaktive Session braucht ein Terminal.", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Slash_commands_help_todo_cost_and_unknown()
    {
        session.Replay();
        session.Type("/help", "/todo", "/cost", "/foo", "/exit", "nie gelesen");

        Assert.Equal(ExitCodes.Ok, await session.StartAsync());

        var screen = session.Screen;
        foreach (var command in new[] { "/mode", "/cost", "/compact", "/clear", "/todo", "/help", "/exit" })
        {
            Assert.Contains(command + " ", screen, StringComparison.Ordinal);
        }

        Assert.Contains("/mode [plan|default|auto-edit|auto]", screen, StringComparison.Ordinal);
        foreach (var command in Werkbank.Cli.Terminal.SlashCommands.All)
        {
            Assert.Contains(command.Description, screen, StringComparison.Ordinal);
        }

        Assert.Contains("Keine Todos.", screen, StringComparison.Ordinal);
        Assert.Contains("Anfragen: 0", screen, StringComparison.Ordinal);
        Assert.Contains("Kosten: $0.00", screen, StringComparison.Ordinal);
        Assert.Contains("Unbekannter Befehl /foo. Hilfe mit /help.", screen, StringComparison.Ordinal);
        Assert.Contains("Ende der Session", screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mode_changes_reach_the_model_and_the_prompt()
    {
        var replay = session.Replay(Answer("Plan."));
        session.Type("/mode yolo", "/mode plan", "/mode plan", "Was tun?");

        await session.StartAsync();

        var screen = session.Screen;
        Assert.Contains("Unbekannter Modus «yolo». Erlaubt: plan, default, auto-edit, auto.", screen, StringComparison.Ordinal);
        Assert.Contains("Modus plan.", screen, StringComparison.Ordinal);
        Assert.Contains("Der Modus ist schon plan.", screen, StringComparison.Ordinal);
        Assert.Contains("plan werkbank ›", screen, StringComparison.Ordinal);
        var messages = Assert.Single(replay.Requests).Messages;
        Assert.Equal(
            ModeNotices.Text(PermissionMode.Default, false) + "\n\n" + ModeNotices.Text(PermissionMode.Plan, false),
            Text(messages[^1]));
    }

    [Fact]
    public async Task Mode_without_argument_offers_a_choice()
    {
        var replay = session.Replay(Answer("ok"));
        session.Type("/mode");
        session.Key(ConsoleKey.DownArrow);
        session.Key(ConsoleKey.DownArrow);
        session.Key(ConsoleKey.Enter);
        session.Type("los");

        await session.StartAsync();

        Assert.Contains("Modus auto-edit.", session.Screen, StringComparison.Ordinal);
        Assert.EndsWith(ModeNotices.Text(PermissionMode.AutoEdit, false), Text(replay.Requests[0].Messages[^1]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Todo_shows_the_list_of_the_model()
    {
        session.Replay(
            ToolCall("toolu_1", "todo_write", new { items = new[] { new { text = "Test lesen", status = "completed" }, new { text = "Fix", status = "in_progress" } } }),
            Answer("Weiter."));
        session.Type("Plane", "/todo");

        await session.StartAsync();

        Assert.Contains("[x] Test lesen\n[>] Fix", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Compact_replaces_the_history_with_a_summary()
    {
        var replay = session.Replay(Answer("Erste."), Answer("## Goal\nX."), Answer("Zweite."));
        session.Type("/compact", "Eins", "/compact", "Zwei", "/cost");

        await session.StartAsync();

        Assert.Contains("Nichts zu kompaktieren.", session.Screen, StringComparison.Ordinal);
        Assert.Contains("Kontext kompaktiert: 1'000 Tokens durch eine Zusammenfassung ersetzt.", session.Screen, StringComparison.Ordinal);
        Assert.Contains("Kompaktierungen: 1", session.Screen, StringComparison.Ordinal);
        Assert.Equal(AgentLoop.CompactPrompt, Text(replay.Requests[1].Messages[^1]));
        Assert.StartsWith("This session was compacted", Text(replay.Requests[2].Messages[0]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Compact_in_mode_server_is_left_to_the_api()
    {
        session.Environment["WERKBANK_LLM_BACKEND"] = "api";
        session.Environment["WERKBANK_COMPACTION"] = "server";
        session.Replay();
        session.Type("/compact");

        await session.StartAsync();

        Assert.Contains("Im Modus server kompaktiert die API selbst.", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clear_starts_a_new_session_in_the_same_sandbox()
    {
        var replay = session.Replay(
            ToolCall("toolu_1", "todo_write", new { items = new[] { new { text = "Alt", status = "pending" } } }),
            Answer("Eins."),
            Answer("Zwei."));
        session.Type("Erste Aufgabe", "/mode auto", "/clear", "/todo", "Zweite Aufgabe");

        await session.StartAsync();

        // Both IDs may carry the same second; the sandbox started with the first one.
        var first = Assert.Single(session.Starts).SessionId;
        var all = session.SessionIds();
        Assert.Equal(2, all.Count);
        string[] ids = [first, all.Single(id => id != first)];
        Assert.Contains($"Neue Session {ids[1]}. Die bisherige lässt sich mit werkbank resume {ids[0]} fortsetzen.", session.Screen, StringComparison.Ordinal);
        Assert.Contains("Keine Todos.", session.Screen, StringComparison.Ordinal);
        Assert.Single(session.Sandboxes);
        var fresh = replay.Requests[2].Messages;
        Assert.Equal(2, fresh.Count);
        Assert.Equal("Zweite Aufgabe", Text(fresh[0]));
        Assert.Equal(ModeNotices.Text(PermissionMode.Auto, false), Text(fresh[1]));
        Assert.Equal(5, session.Store.Load(ids[0]).Messages.Count);
        Assert.Contains($"Fortsetzen mit: werkbank resume {ids[1]}", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ctrl_c_stops_the_run_and_the_session_goes_on()
    {
        var replay = new Core.Llm.Replay.ReplayModelClient(new Core.Llm.Replay.ReplayScript([Answer("Zweite Antwort.")]));
        session.ModelClient = new InterruptingModel(session.Interrupts, replay);
        session.Type("Lange Aufgabe", "Neue Aufgabe");

        Assert.Equal(ExitCodes.Ok, await session.StartAsync());

        Assert.Contains("Abgebrochen.", session.Screen, StringComparison.Ordinal);
        Assert.Contains("Zweite Antwort.", session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Network_is_shown_all_the_time_and_recorded()
    {
        session.Replay(Answer("ok"));
        session.Type("Hallo");

        await session.StartAsync("--allow-network");

        Assert.True(session.Starts[0].Options.AllowNetwork);
        Assert.Contains("Netzwerk in der Sandbox ist an.", session.Screen, StringComparison.Ordinal);
        Assert.Equal(3, session.Screen.Split("[Netzwerk an] default werkbank ›").Length);
        var saved = session.Store.Load(Assert.Single(session.SessionIds()));
        Assert.True(saved.Header.NetworkAllowed);
        Assert.Contains("- Network in the sandbox: yes", saved.Header.SystemPrompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("n")]
    public async Task Without_a_clear_yes_the_sandbox_has_no_network(string answer)
    {
        session.NetworkAnswer = answer;
        session.Replay(Answer("ok"));
        session.Type("Hallo");

        Assert.Equal(ExitCodes.Ok, await session.StartAsync());

        Assert.Contains(NetworkQuestion, session.Screen, StringComparison.Ordinal);
        Assert.Contains("[j/n] (n):", session.Screen, StringComparison.Ordinal);
        Assert.False(session.Starts[0].Options.AllowNetwork);
        Assert.DoesNotContain("[Netzwerk an]", session.Screen, StringComparison.Ordinal);
        Assert.False(session.Store.Load(Assert.Single(session.SessionIds())).Header.NetworkAllowed);
    }

    [Fact]
    public async Task A_yes_gives_the_sandbox_network()
    {
        session.NetworkAnswer = "j";
        session.Replay(Answer("ok"));
        session.Type("Hallo");

        Assert.Equal(ExitCodes.Ok, await session.StartAsync());

        Assert.True(session.Starts[0].Options.AllowNetwork);
        Assert.Contains("Netzwerk in der Sandbox ist an.", session.Screen, StringComparison.Ordinal);
        Assert.Contains("[Netzwerk an] default werkbank ›", session.Screen, StringComparison.Ordinal);
        Assert.True(session.Store.Load(Assert.Single(session.SessionIds())).Header.NetworkAllowed);
    }

    [Fact]
    public async Task An_invalid_answer_is_asked_again()
    {
        session.NetworkAnswer = "ja bitte";
        session.Replay(Answer("ok"));
        session.Type("n", "Hallo");

        Assert.Equal(ExitCodes.Ok, await session.StartAsync());

        Assert.Contains("Bitte j oder n eingeben.", session.Screen, StringComparison.Ordinal);
        Assert.False(session.Starts[0].Options.AllowNetwork);
    }

    [Fact]
    public async Task With_allow_network_there_is_no_question()
    {
        session.Replay(Answer("ok"));
        session.Type("Hallo");

        await session.StartAsync("--allow-network");

        Assert.DoesNotContain(NetworkQuestion, session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_git_directory_there_is_no_question()
    {
        Directory.Delete(Path.Join(session.Workspace, ".git"));

        await session.StartAsync();

        Assert.DoesNotContain(NetworkQuestion, session.Screen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_answer_nothing_starts()
    {
        session.NetworkAnswer = null;

        Assert.Equal(ExitCodes.Error, await session.StartAsync());

        Assert.Contains("Abgebrochen.", session.Screen, StringComparison.Ordinal);
        Assert.Empty(session.Starts);
        Assert.Empty(session.SessionIds());
    }

    [Fact]
    public async Task Resume_does_not_ask_about_network()
    {
        session.Replay(Answer("Erste Antwort."));
        session.Type("Erste Aufgabe");
        await session.StartAsync();
        var id = Assert.Single(session.SessionIds());

        session.Replay(Answer("Weiter."));
        session.Type("Weiter");
        Assert.Equal(ExitCodes.Ok, await session.RunAsync("resume", id));

        Assert.Equal(2, session.Screen.Split(NetworkQuestion).Length);
        Assert.False(session.Starts[1].Options.AllowNetwork);
    }

    [Fact]
    public async Task Resume_continues_with_the_saved_prompt_history_todos_network_and_image()
    {
        session.Replay(
            ToolCall("toolu_1", "todo_write", new { items = new[] { new { text = "Weitermachen", status = "in_progress" } } }),
            Answer("Erste Antwort."));
        session.Type("Erste Aufgabe");
        await session.StartAsync("--allow-network");
        var id = Assert.Single(session.SessionIds());
        var saved = session.Store.Load(id);

        var replay = session.Replay(Answer("Weiter geht's."));
        session.Type("/todo", "Weiter");
        var exitCode = await session.RunAsync("resume", id);

        Assert.Equal(ExitCodes.Ok, exitCode);
        Assert.Contains($"Session {id} fortgesetzt (5 Nachrichten); die Sandbox ist neu.", session.Screen, StringComparison.Ordinal);
        Assert.Contains("[>] Weitermachen", session.Screen, StringComparison.Ordinal);
        var request = Assert.Single(replay.Requests);
        Assert.Equal(saved.Header.SystemPrompt, request.System);
        Assert.Equal("Erste Aufgabe", Text(request.Messages[0]));
        Assert.Equal("Weiter", Text(request.Messages[^2]));
        Assert.Equal(AgentLoop.ResumeNotice + "\n\n" + ModeNotices.Text(PermissionMode.Default, false), Text(request.Messages[^1]));
        var start = session.Starts[1];
        Assert.Equal((id, true, saved.Header.SandboxImage), (start.SessionId, start.Options.AllowNetwork, start.Options.Image));
        Assert.True(session.Sandboxes[1].Disposed);
    }

    [Fact]
    public async Task Resume_of_an_unknown_session_fails()
    {
        Assert.Equal(ExitCodes.Error, await session.RunAsync("resume", "20261204-120000-abcdef"));

        Assert.Contains("20261204-120000-abcdef", session.Screen, StringComparison.Ordinal);
        Assert.Empty(session.Starts);
    }

    [Fact]
    public async Task Resume_without_the_workspace_fails()
    {
        session.Replay(Answer("ok"));
        session.Type("Hallo");
        await session.StartAsync();
        var id = Assert.Single(session.SessionIds());
        Directory.Delete(session.Workspace, recursive: true);

        Assert.Equal(ExitCodes.Error, await session.RunAsync("resume", id));

        Assert.Contains($"Den Workspace {session.Workspace} gibt es nicht.", session.Screen, StringComparison.Ordinal);
        Assert.Single(session.Starts);
    }

    /// <summary>Presses Ctrl+C during the first request, then answers from the replay.</summary>
    private sealed class InterruptingModel(Werkbank.Cli.Terminal.Interrupts interrupts, IModelClient next) : IModelClient
    {
        private bool first = true;

        public async Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default)
        {
            if (first)
            {
                first = false;
                interrupts.Interrupt();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return await next.SendAsync(request, observer, cancellationToken);
        }
    }
}
