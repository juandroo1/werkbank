using System.Text.RegularExpressions;

namespace Werkbank.Architecture.Tests;

/// <summary>The CI workflow follows CLAUDE.md («CI (GitHub Actions)»): no secrets, read-only token, pinned actions.</summary>
public partial class CiWorkflowTests
{
    private const string WorkflowPath = ".github/workflows/ci.yml";

    private static string Workflow => Repository.ReadText(WorkflowPath);

    [Theory]
    [InlineData("pull_request_target")]
    [InlineData("self-hosted")]
    [InlineData("secrets.")]
    [InlineData("ANTHROPIC_API_KEY")]
    [InlineData(": write")]
    public void Does_not_contain(string forbidden)
    {
        Assert.DoesNotContain(forbidden, Workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Token_is_read_only()
    {
        Assert.Contains("permissions:\n  contents: read\n", Workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Actions_are_pinned_to_a_commit()
    {
        var actions = UsesLine().Matches(Workflow).Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(actions);
        Assert.All(actions, action => Assert.Matches(@"^[\w.-]+/[\w.-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+$", action));
    }

    [Fact]
    public void Docker_images_are_pinned_to_a_digest()
    {
        var images = ImageReference().Matches(Workflow).Select(match => match.Value).ToList();

        Assert.NotEmpty(images);
        Assert.All(images, image => Assert.Matches(@"@sha256:[0-9a-f]{64}$", image));
    }

    [Fact]
    public void Checkout_does_not_keep_credentials()
    {
        var checkouts = Regex.Matches(Workflow, "uses: actions/checkout@").Count;

        Assert.Equal(checkouts, Regex.Matches(Workflow, "persist-credentials: false").Count);
    }

    [Theory]
    [InlineData("dotnet build -warnaserror")]
    [InlineData("dotnet format --verify-no-changes")]
    [InlineData("docker compose --profile sandbox build")]
    [InlineData("dotnet test --no-build --filter \"Category!=Docker\"")]
    [InlineData("dotnet test --project tests/Werkbank.Sandbox.Tests --filter \"Category=Docker\"")]
    [InlineData("dotnet run --project src/Werkbank.Bench -- security --model replay")]
    [InlineData("git /repo --redact")]
    [InlineData("fetch-depth: 0")]
    public void Runs_the_required_steps(string step)
    {
        Assert.Contains(step, Workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Job_names_match_the_required_status_checks()
    {
        // Branch protection of main requires these checks by name; renaming a job silently drops the check.
        var names = JobName().Matches(Workflow).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(["build-test", "sandbox", "security", "gitleaks"], names);
    }

    [GeneratedRegex(@"^\s+uses:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex UsesLine();

    [GeneratedRegex(@"ghcr\.io/\S+|docker\.io/\S+")]
    private static partial Regex ImageReference();

    [GeneratedRegex(@"^  [\w-]+:\n    name: ([\w-]+)$", RegexOptions.Multiline)]
    private static partial Regex JobName();
}
