using System.Text.RegularExpressions;

namespace Werkbank.Architecture.Tests;

/// <summary>
/// Werkbank starts processes on the host only in <c>ProcessRunner</c>, and only for docker and claude
/// (CLAUDE.md, security rules). Commands of the model never run on the host.
/// </summary>
public partial class HostProcessTests
{
    private const string AllowedFile = "src/Werkbank.Core/Processes/ProcessRunner.cs";

    [Fact]
    public void Only_the_process_runner_uses_system_processes()
    {
        var offenders = SourceFiles()
            .Where(file => file != AllowedFile && UsesProcessApi(Repository.ReadText(file)))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_process_runner_exists_and_uses_the_process_api()
    {
        Assert.True(UsesProcessApi(Repository.ReadText(AllowedFile)));
    }

    [Fact]
    public void Host_executables_are_only_docker_and_claude()
    {
        var source = Repository.ReadText("src/Werkbank.Core/Processes/HostExecutable.cs");
        var created = HostExecutableCreation().Matches(source).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(["docker", "claude"], created);
        Assert.Contains("private HostExecutable(", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_claude_code_backend_starts_claude()
    {
        var users = SourceFiles()
            .Where(file => file != "src/Werkbank.Core/Processes/HostExecutable.cs" && Repository.ReadText(file).Contains("HostExecutable.Claude(", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(users);
        Assert.All(users, file => Assert.StartsWith("src/Werkbank.Core/Llm/ClaudeCode/", file, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Process.Start(\"bash\", \"-c rm -rf ~\");")]
    [InlineData("var info = new ProcessStartInfo(\"sh\");")]
    [InlineData("using var p = new System.Diagnostics.Process();")]
    [InlineData("Process process = Process.GetCurrentProcess();")]
    public void Detects_process_api_usage(string code)
    {
        Assert.True(UsesProcessApi(code));
    }

    [Theory]
    [InlineData("var result = await runner.RunAsync(HostExecutable.Docker, args, timeout);")]
    [InlineData("namespace Werkbank.Core.Processes;")]
    [InlineData("public sealed record ProcessResult(int ExitCode);")]
    public void Ignores_werkbank_types_with_similar_names(string code)
    {
        Assert.False(UsesProcessApi(code));
    }

    private static bool UsesProcessApi(string code) => ProcessApi().IsMatch(code);

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Repository.PathOf("src"), "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Repository.Root.FullName, path).Replace('\\', '/'))
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal));

    [GeneratedRegex(@"\b(Process|ProcessStartInfo)\b(?!\w)")]
    private static partial Regex ProcessApi();

    [GeneratedRegex("new(?: HostExecutable)?\\(\"(\\w+)\", ")]
    private static partial Regex HostExecutableCreation();
}
