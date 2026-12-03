using System.Text.RegularExpressions;

namespace Werkbank.Architecture.Tests;

/// <summary>
/// The Anthropic SDK is used only in the Anthropic implementation of <c>IModelClient</c>, pinned exactly, and tests
/// never call the real API (CLAUDE.md, code conventions and security rules).
/// </summary>
public partial class ModelClientTests
{
    private const string AnthropicFolder = "src/Werkbank.Core/Llm/Anthropic/";
    private const string FakeApi = "tests/Werkbank.Core.Tests/Llm/Anthropic/FakeAnthropicApi.cs";

    [Fact]
    public void Only_the_anthropic_implementation_uses_the_sdk()
    {
        var users = CodeFiles("src").Where(file => SdkUsing().IsMatch(Repository.ReadText(file))).ToList();

        Assert.NotEmpty(users);
        Assert.All(users, file => Assert.StartsWith(AnthropicFolder, file, StringComparison.Ordinal));
    }

    [Fact]
    public void The_sdk_package_is_pinned_exactly_and_referenced_only_by_core()
    {
        var packages = Repository.ReadText("Directory.Packages.props");
        var references = Directory.EnumerateFiles(Repository.Root.FullName, "*.csproj", SearchOption.AllDirectories)
            .Where(path => Repository.ReadText(Path.GetRelativePath(Repository.Root.FullName, path)).Contains("PackageReference Include=\"Anthropic\"", StringComparison.Ordinal))
            .Select(path => Path.GetFileName(path))
            .ToList();

        Assert.Matches(@"<PackageVersion Include=""Anthropic"" Version=""\[\d+\.\d+\.\d+\]"" />", packages);
        Assert.Equal(["Werkbank.Core.csproj"], references);
    }

    [Fact]
    public void Tests_create_the_anthropic_client_only_through_the_fake_api()
    {
        var creators = CodeFiles("tests")
            .Where(file => ClientCreation().IsMatch(Repository.ReadText(file)))
            .ToList();

        Assert.Equal([FakeApi], creators);
        Assert.Contains("new HttpClient(this", Repository.ReadText(FakeApi), StringComparison.Ordinal);
    }

    private static IEnumerable<string> CodeFiles(string folder) =>
        Directory.EnumerateFiles(Repository.PathOf(folder), "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Repository.Root.FullName, path).Replace('\\', '/'))
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal));

    [GeneratedRegex(@"^using (global::)?Anthropic(\.|;)", RegexOptions.Multiline)]
    private static partial Regex SdkUsing();

    [GeneratedRegex(@"new AnthropicModelClient\(|new\(""sk-ant|AnthropicModelClient\s+\w+\s*=\s*new\(")]
    private static partial Regex ClientCreation();
}
