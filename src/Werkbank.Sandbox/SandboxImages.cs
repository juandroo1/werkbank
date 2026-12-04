namespace Werkbank.Sandbox;

/// <summary>
/// The sandbox images (plan.md, section 6), built with <c>docker compose --profile sandbox build</c>.
/// Names and tag must match docker-compose.yml (architecture test); the tag is bumped with every Dockerfile change.
/// </summary>
public static class SandboxImages
{
    public const string Tag = "3";

    public const string BuildCommand = "docker compose --profile sandbox build";

    private static readonly EnumerationOptions Shallow = new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = 2,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
    };

    public static string Dotnet { get; } = $"werkbank/sandbox-dotnet:{Tag}";

    public static string Python { get; } = $"werkbank/sandbox-python:{Tag}";

    public static string Node { get; } = $"werkbank/sandbox-node:{Tag}";

    public static IReadOnlyList<string> All { get; } = [Dotnet, Python, Node];

    /// <summary>
    /// The image for a workspace, from the files near its root: .NET projects or solutions mean dotnet, <c>package.json</c>
    /// or TypeScript mean node, everything else python.
    /// </summary>
    public static string ForWorkspace(string workspace)
    {
        var names = new DirectoryInfo(workspace).EnumerateFiles("*", Shallow).Select(file => file.Name).ToList();
        if (names.Any(name => name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)))
        {
            return Dotnet;
        }

        if (names.Any(name => name.Equals("package.json", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)))
        {
            return Node;
        }

        return Python;
    }

    /// <summary>The project language of an image, for the system prompt.</summary>
    public static string Language(string image) =>
        image == Dotnet ? ".NET (C#)"
        : image == Node ? "JavaScript/TypeScript (Node.js)"
        : image == Python ? "Python"
        : throw new ArgumentException($"Unbekanntes Sandbox-Image «{image}».", nameof(image));
}
