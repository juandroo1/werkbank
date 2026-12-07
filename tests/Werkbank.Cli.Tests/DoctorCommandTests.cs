using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;
using Werkbank.Sandbox;
using Werkbank.Tests.Shared;

namespace Werkbank.Cli.Tests;

public class DoctorCommandTests
{
    private const string SecretKey = "sk-ant-api03-test-secret-value";

    [Fact]
    public async Task Reports_ok_and_exit_0_when_everything_is_ready()
    {
        var runner = new FakeProcessRunner()
            .WithHealthyDocker()
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)\n", ""));

        var (exitCode, output) = await RunDoctorAsync(Configuration(), runner);

        Assert.Equal(ExitCodes.Ok, exitCode);
        Assert.Contains("Docker        ok      29.9.3 (linux/x86_64, Docker Desktop)", output, StringComparison.Ordinal);
        Assert.All(SandboxImages.All, image => Assert.Contains($"Image         ok      {image}", output, StringComparison.Ordinal));
        Assert.Contains("Backend       ok      claude-code: 2.1.335 (Claude Code)", output, StringComparison.Ordinal);
        Assert.DoesNotContain("fehler", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_when_the_docker_daemon_is_not_reachable()
    {
        var runner = new FakeProcessRunner()
            .On("docker", ["info"], new ProcessResult(1, "", "Cannot connect to the Docker daemon at unix:///var/run/docker.sock.\n"))
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));

        var (exitCode, output) = await RunDoctorAsync(Configuration(), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("Docker        fehler  Docker-Daemon nicht erreichbar: Cannot connect to the Docker daemon", output, StringComparison.Ordinal);
        Assert.Contains("übersprungen (Docker nicht verfügbar)", output, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Calls, call => call.Program == "docker" && call.Arguments[0] == "image");
    }

    [Fact]
    public async Task Fails_when_docker_is_not_installed()
    {
        var runner = new FakeProcessRunner()
            .On("docker", ["info"], FakeProcessRunner.NotFound("docker"))
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));

        var (exitCode, output) = await RunDoctorAsync(Configuration(), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("'docker' wurde nicht gefunden", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_with_windows_containers()
    {
        var runner = new FakeProcessRunner()
            .On("docker", ["info"], new ProcessResult(0, "29.9.3|windows|x86_64|Docker Desktop", ""))
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));

        var (exitCode, output) = await RunDoctorAsync(Configuration(), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("Werkbank braucht Linux-Container", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_the_build_command_when_an_image_is_missing()
    {
        var runner = new FakeProcessRunner()
            .WithHealthyDocker()
            .On("docker", ["image", "inspect", "--format", "{{.Id}}", SandboxImages.Node], new ProcessResult(1, "", "No such image"))
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));

        var (exitCode, output) = await RunDoctorAsync(Configuration(), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains($"Image         fehlt   {SandboxImages.Node} – im geklonten Werkbank-Repo bauen mit: docker compose --profile sandbox build", output, StringComparison.Ordinal);
        Assert.Contains($"Image         ok      {SandboxImages.Dotnet}", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_for_backend_api_without_key()
    {
        var runner = new FakeProcessRunner().WithHealthyDocker();

        var (exitCode, output) = await RunDoctorAsync(Configuration(("WERKBANK_LLM_BACKEND", "api")), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("Backend       fehler  api: ANTHROPIC_API_KEY ist nicht gesetzt", output, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Calls, call => call.Program == "claude");
    }

    [Fact]
    public async Task Never_prints_the_api_key()
    {
        var runner = new FakeProcessRunner()
            .WithHealthyDocker()
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));

        var (apiExit, apiOutput) = await RunDoctorAsync(Configuration(("WERKBANK_LLM_BACKEND", "api"), ("ANTHROPIC_API_KEY", SecretKey)), runner);
        var (_, aboOutput) = await RunDoctorAsync(Configuration(("ANTHROPIC_API_KEY", SecretKey)), runner);

        Assert.Equal(ExitCodes.Ok, apiExit);
        Assert.Contains("Backend       ok      api: API-Key gesetzt", apiOutput, StringComparison.Ordinal);
        Assert.Contains("API-Key       –       gesetzt (nur für Backend api nötig)", aboOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, apiOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, aboOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_for_backend_claude_code_without_cli()
    {
        var runner = new FakeProcessRunner()
            .WithHealthyDocker()
            .On("claude", ["--version"], FakeProcessRunner.NotFound("claude"));

        var (exitCode, output) = await RunDoctorAsync(Configuration(), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("Backend       fehler  claude-code: 'claude' wurde nicht gefunden", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uses_the_configured_claude_executable()
    {
        var runner = new FakeProcessRunner()
            .WithHealthyDocker()
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));

        await RunDoctorAsync(Configuration(("WERKBANK_CLAUDE_EXECUTABLE", @"C:\tools\claude.exe")), runner);

        Assert.Contains(runner.Calls, call => call.Program == "claude" && call.FileName == @"C:\tools\claude.exe");
    }

    [Fact]
    public async Task Lists_configuration_errors_and_still_checks_docker()
    {
        var runner = new FakeProcessRunner().WithHealthyDocker();

        var (exitCode, output) = await RunDoctorAsync(Configuration(("WERKBANK_LLM_BACKEND", "openai")), runner);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("Konfiguration fehler", output, StringComparison.Ordinal);
        Assert.Contains("WERKBANK_LLM_BACKEND: «openai» ist ungültig (erlaubt: claude-code, api, replay).", output, StringComparison.Ordinal);
        Assert.Contains("Docker        ok", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Doctor_is_reachable_through_the_command_line()
    {
        var runner = new FakeProcessRunner()
            .WithHealthyDocker()
            .On("claude", ["--version"], new ProcessResult(0, "2.1.335 (Claude Code)", ""));
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await WerkbankCli.RunAsync(["doctor"], output, error, Configuration(), runner, Unused, TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Ok, exitCode);
        Assert.Contains("Backend       ok", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_arguments_are_a_usage_error()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await WerkbankCli.RunAsync(["doctor", "--nope"], output, error, Configuration(), new FakeProcessRunner(), Unused, TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.Contains("--nope", error.ToString(), StringComparison.Ordinal);
    }

    private static SessionStore Unused => new(Path.Combine(Path.GetTempPath(), "werkbank-unused-sessions"));

    private static ConfigurationResult Configuration(params (string Key, string Value)[] variables) =>
        WerkbankConfiguration.Load(variables.ToDictionary(pair => pair.Key, pair => (string?)pair.Value), []);

    private static async Task<(int ExitCode, string Output)> RunDoctorAsync(ConfigurationResult configuration, FakeProcessRunner runner)
    {
        using var output = new StringWriter();
        var exitCode = await new DoctorCommand(configuration, runner).RunAsync(output, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString().ReplaceLineEndings("\n"));
    }
}
