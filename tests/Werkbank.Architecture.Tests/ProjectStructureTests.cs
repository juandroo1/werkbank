using System.Xml.Linq;

namespace Werkbank.Architecture.Tests;

/// <summary>The solution matches the project structure in CLAUDE.md and keeps the shared build rules.</summary>
public class ProjectStructureTests
{
    private static readonly string[] SourceProjects =
    [
        "Werkbank.Bench",
        "Werkbank.Cli",
        "Werkbank.Core",
        "Werkbank.Permissions",
        "Werkbank.Sandbox",
        "Werkbank.Tools",
    ];

    [Fact]
    public void Solution_contains_every_project_on_disk_and_nothing_else()
    {
        var inSolution = Repository.ReadXml("Werkbank.slnx")
            .Descendants("Project")
            .Select(project => project.Attribute("Path")!.Value.Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(Repository.ProjectFiles(), inSolution);
    }

    [Fact]
    public void Source_projects_match_the_structure_in_claude_md()
    {
        var onDisk = Repository.ProjectFiles()
            .Where(path => path.StartsWith("src/", StringComparison.Ordinal))
            .Select(Path.GetFileNameWithoutExtension)
            .ToList();

        Assert.Equal(SourceProjects, onDisk);

        var claudeMd = Repository.ReadText("CLAUDE.md");
        Assert.All(SourceProjects, project => Assert.Contains($"{project}/", claudeMd, StringComparison.Ordinal));
    }

    [Fact]
    public void Shared_build_props_enforce_nullable_and_warnings_as_errors()
    {
        var properties = Repository.ReadXml("Directory.Build.props").Descendants("PropertyGroup").Elements().ToList();

        Assert.Equal("enable", properties.Single(element => element.Name == "Nullable").Value);
        Assert.Equal("true", properties.Single(element => element.Name == "TreatWarningsAsErrors").Value);
        Assert.Equal("net10.0", properties.Single(element => element.Name == "TargetFramework").Value);
    }

    [Fact]
    public void No_project_overrides_the_shared_build_rules()
    {
        string[] guarded = ["Nullable", "TreatWarningsAsErrors", "TargetFramework", "WarningsNotAsErrors", "NoWarn"];

        foreach (var project in Repository.ProjectFiles())
        {
            var overridden = Repository.ReadXml(project)
                .Descendants("PropertyGroup")
                .Elements()
                .Select(element => element.Name.LocalName)
                .Intersect(guarded, StringComparer.Ordinal)
                .ToList();

            Assert.True(overridden.Count == 0, $"{project} overrides {string.Join(", ", overridden)}");
        }
    }

    [Fact]
    public void Package_versions_are_managed_centrally()
    {
        foreach (var project in Repository.ProjectFiles())
        {
            var withVersion = Repository.ReadXml(project)
                .Descendants("PackageReference")
                .Where(reference => reference.Attribute("Version") is not null)
                .Select(reference => reference.Attribute("Include")!.Value)
                .ToList();

            Assert.True(withVersion.Count == 0, $"{project} sets a package version: {string.Join(", ", withVersion)}");
        }

        var central = Repository.ReadXml("Directory.Packages.props");
        Assert.Equal("true", central.Descendants("ManagePackageVersionsCentrally").Single().Value);
    }

    [Fact]
    public void The_terminal_ui_package_is_used_only_by_the_cli()
    {
        var users = Repository.ProjectFiles()
            .Where(project => Repository.ReadXml(project)
                .Descendants("PackageReference")
                .Any(reference => reference.Attribute("Include")?.Value == "Spectre.Console"))
            .Select(project => Path.GetFileName(project))
            .ToList();

        // Everything shown in the terminal passes the cleaning of the CLI (spec AK-1.5).
        Assert.Equal(["Werkbank.Cli.csproj"], users);
    }

    [Fact]
    public void The_chart_package_is_used_only_by_the_bench()
    {
        var users = Repository.ProjectFiles()
            .Where(project => Repository.ReadXml(project)
                .Descendants("PackageReference")
                .Any(reference => reference.Attribute("Include")?.Value == "ScottPlot"))
            .Select(project => Path.GetFileName(project))
            .ToList();

        // The report is the only place with charts (plan.md, section 2); the agent does not need native graphics libraries.
        Assert.Equal(["Werkbank.Bench.csproj"], users);
    }

    [Fact]
    public void Sdk_is_pinned_in_global_json()
    {
        var globalJson = Repository.ReadText("global.json");

        Assert.Matches("\"version\":\\s*\"10\\.0\\.\\d+\"", globalJson);
        Assert.Contains("\"rollForward\": \"latestPatch\"", globalJson, StringComparison.Ordinal);
    }
}
