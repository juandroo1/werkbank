using System.Text.RegularExpressions;

namespace Werkbank.Architecture.Tests;

/// <summary>
/// The release workflow and the package follow plan.md (decision log 2026-12-07): it runs only for version tags, its only
/// write permission is <c>packages: write</c>, it uses no secrets, and only the CLI is packed, as the tool <c>werkbank</c>.
/// </summary>
public sealed class ReleaseWorkflowTests
{
    private const string WorkflowPath = ".github/workflows/release.yml";

    private static string Workflow => Repository.ReadText(WorkflowPath);

    [Fact]
    public void The_release_workflow_follows_the_rules()
    {
        Assert.Empty(ReleaseWorkflow.Problems(Workflow));
    }

    [Theory]
    [InlineData("dotnet pack src/Werkbank.Cli --no-build -c Release")]
    [InlineData("dotnet test --no-build -c Release --filter \"Category!=Docker\"")]
    [InlineData("dotnet build -warnaserror")]
    [InlineData("dotnet nuget push")]
    [InlineData("https://nuget.pkg.github.com/$OWNER/index.json")]
    public void Builds_tests_and_publishes(string step)
    {
        Assert.Contains(step, Workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pull_request_trigger_is_reported()
    {
        var workflow = Workflow.Replace("on:\n  push:\n    tags: [\"v*\"]\n", "on:\n  pull_request:\n  push:\n    tags: [\"v*\"]\n", StringComparison.Ordinal);

        Assert.Contains("Trigger: only push of tags v*", ReleaseWorkflow.Problems(workflow));
    }

    [Fact]
    public void A_push_to_branches_is_reported()
    {
        var workflow = Workflow.Replace("    tags: [\"v*\"]\n", "    branches: [main]\n", StringComparison.Ordinal);

        Assert.Contains("Trigger: only push of tags v*", ReleaseWorkflow.Problems(workflow));
    }

    [Theory]
    [InlineData("  contents: write\n")]
    [InlineData("  id-token: write\n")]
    public void An_additional_write_permission_is_reported(string permission)
    {
        var workflow = Workflow.Replace("  packages: write\n", "  packages: write\n" + permission, StringComparison.Ordinal);

        Assert.Contains("Permissions: exactly contents: read and packages: write", ReleaseWorkflow.Problems(workflow));
    }

    [Fact]
    public void Write_all_is_reported()
    {
        var workflow = Workflow.Replace("permissions:\n  contents: read\n  packages: write\n", "permissions: write-all\n", StringComparison.Ordinal);

        Assert.Contains("Permissions: exactly contents: read and packages: write", ReleaseWorkflow.Problems(workflow));
    }

    [Fact]
    public void A_secret_is_reported()
    {
        var workflow = Workflow.Replace("${{ github.token }}", "${{ secrets.NUGET_API_KEY }}", StringComparison.Ordinal);

        Assert.Contains("Uses no secrets", ReleaseWorkflow.Problems(workflow));
    }

    [Fact]
    public void An_unpinned_action_is_reported()
    {
        var workflow = Workflow.Replace("actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1", "actions/checkout@v7", StringComparison.Ordinal);

        Assert.Contains("Actions pinned to a commit: actions/checkout@v7", ReleaseWorkflow.Problems(workflow));
    }

    [Fact]
    public void A_checkout_that_keeps_credentials_is_reported()
    {
        var workflow = Workflow.Replace("persist-credentials: false", "persist-credentials: true", StringComparison.Ordinal);

        Assert.Contains("Checkout without credentials", ReleaseWorkflow.Problems(workflow));
    }

    [Fact]
    public void The_cli_is_packed_as_the_tool_werkbank()
    {
        var project = Repository.ReadXml("src/Werkbank.Cli/Werkbank.Cli.csproj");
        string? Property(string name) => project.Descendants(name).SingleOrDefault()?.Value;

        Assert.Equal("true", Property("PackAsTool"));
        Assert.Equal("werkbank", Property("ToolCommandName"));
        Assert.Equal("Werkbank", Property("PackageId"));
        Assert.Equal("MIT", Property("PackageLicenseExpression"));
        Assert.Equal("https://github.com/juandroo1/werkbank", Property("RepositoryUrl"));
        Assert.True(File.Exists(Repository.PathOf("src/Werkbank.Cli/" + Property("PackageReadmeFile"))));
    }

    [Fact]
    public void Only_the_cli_is_packable()
    {
        Assert.Equal("false", Repository.ReadXml("Directory.Build.props").Descendants("IsPackable").Single().Value);

        var packable = Repository.ProjectFiles()
            .Where(path => Repository.ReadXml(path).Descendants("IsPackable").Any(element => element.Value == "true"))
            .ToList();

        Assert.Equal(["src/Werkbank.Cli/Werkbank.Cli.csproj"], packable);
    }
}

/// <summary>Checks the rules of the release workflow; returns one entry per broken rule.</summary>
internal static partial class ReleaseWorkflow
{
    public static IReadOnlyList<string> Problems(string workflow)
    {
        var problems = new List<string>();

        if (Block(workflow, "on") != "  push:\n    tags: [\"v*\"]\n")
        {
            problems.Add("Trigger: only push of tags v*");
        }

        if (Block(workflow, "permissions") != "  contents: read\n  packages: write\n"
            || workflow.Contains("write-all", StringComparison.Ordinal)
            || WritePermission().Matches(workflow).Count != 1)
        {
            problems.Add("Permissions: exactly contents: read and packages: write");
        }

        if (workflow.Contains("secrets.", StringComparison.Ordinal))
        {
            problems.Add("Uses no secrets");
        }

        if (workflow.Contains("self-hosted", StringComparison.Ordinal) || workflow.Contains("pull_request", StringComparison.Ordinal))
        {
            problems.Add("No self-hosted runners and no pull request trigger");
        }

        foreach (var action in UsesLine().Matches(workflow).Select(match => match.Groups[1].Value))
        {
            if (!PinnedAction().IsMatch(action))
            {
                problems.Add($"Actions pinned to a commit: {action}");
            }
        }

        if (Regex.Matches(workflow, "uses: actions/checkout@").Count != Regex.Matches(workflow, "persist-credentials: false").Count)
        {
            problems.Add("Checkout without credentials");
        }

        return problems;
    }

    // The indented lines below a top-level key such as "on:"; null if the key is missing or has an inline value.
    private static string? Block(string workflow, string key)
    {
        var match = Regex.Match(workflow, $@"^{key}:\n((?:  .*\n)+)", RegexOptions.Multiline);
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"^\s+uses:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex UsesLine();

    [GeneratedRegex(@"^[\w.-]+/[\w.-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+$")]
    private static partial Regex PinnedAction();

    [GeneratedRegex(@":\s*write\b")]
    private static partial Regex WritePermission();
}
