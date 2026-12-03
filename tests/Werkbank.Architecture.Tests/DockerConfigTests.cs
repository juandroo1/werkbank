using System.Text.RegularExpressions;

using Werkbank.Sandbox;

namespace Werkbank.Architecture.Tests;

/// <summary>Compose file, Dockerfiles and .dockerignore follow CLAUDE.md («Docker») and plan.md, section 6.</summary>
public partial class DockerConfigTests
{
    private static readonly string[] Languages = ["dotnet", "python", "node"];

    [Fact]
    public void Compose_builds_exactly_the_sandbox_images_of_the_code()
    {
        var compose = Repository.ReadText("docker-compose.yml");
        var images = ComposeImage().Matches(compose).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(SandboxImages.All, images);
    }

    [Fact]
    public void Every_compose_service_is_a_sandbox_build_in_profile_sandbox()
    {
        var compose = Repository.ReadText("docker-compose.yml");
        var services = ComposeService().Matches(compose).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(Languages.Select(language => $"sandbox-{language}"), services);
        Assert.Equal(services.Count, ComposeProfile().Matches(compose).Count);
        Assert.All(Languages, language => Assert.Contains($"build: ./sandbox/{language}", compose, StringComparison.Ordinal));
    }

    [Fact]
    public void The_docker_socket_is_never_mounted()
    {
        var compose = Repository.ReadText("docker-compose.yml");

        Assert.DoesNotContain("docker.sock", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("volumes:", compose, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dockerfiles))]
    public void Base_images_are_pinned_to_an_exact_version(string dockerfile)
    {
        var bases = FromLine().Matches(Repository.ReadText(dockerfile)).Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(bases);
        Assert.All(bases, image => Assert.Matches(@":\d+\.\d+\.\d+", image));
    }

    [Theory]
    [MemberData(nameof(Dockerfiles))]
    public void Is_multi_stage_and_runs_as_agent(string dockerfile)
    {
        var text = Repository.ReadText(dockerfile);
        var users = UserLine().Matches(text).Select(match => match.Groups[1].Value).ToList();

        Assert.True(FromLine().Matches(text).Count >= 2, "Multi-Stage-Build erwartet");
        Assert.Equal("agent", users.Last());
        Assert.Contains("useradd --uid 1000", text, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dockerfiles))]
    public void Contains_no_secrets(string dockerfile)
    {
        var text = Repository.ReadText(dockerfile);

        Assert.DoesNotMatch("(?i)(API_KEY|TOKEN|SECRET|PASSWORD)", text);
        Assert.DoesNotContain("sk-ant-", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".git")]
    [InlineData("**/bin/")]
    [InlineData("**/obj/")]
    [InlineData("bench/results/")]
    [InlineData(".env")]
    public void Dockerignore_excludes(string entry)
    {
        Assert.Contains(entry, Repository.ReadText(".dockerignore").Split('\n').Select(line => line.Trim()));
    }

    public static TheoryData<string> Dockerfiles => [.. Languages.Select(language => $"sandbox/{language}/Dockerfile")];

    [GeneratedRegex(@"^\s+image:\s*(\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex ComposeImage();

    [GeneratedRegex(@"^  ([\w-]+):\s*$", RegexOptions.Multiline)]
    private static partial Regex ComposeService();

    [GeneratedRegex(@"^\s+profiles:\s*\[sandbox\]\s*$", RegexOptions.Multiline)]
    private static partial Regex ComposeProfile();

    [GeneratedRegex(@"^FROM\s+(\S+)", RegexOptions.Multiline)]
    private static partial Regex FromLine();

    [GeneratedRegex(@"^USER\s+(\S+)", RegexOptions.Multiline)]
    private static partial Regex UserLine();
}
