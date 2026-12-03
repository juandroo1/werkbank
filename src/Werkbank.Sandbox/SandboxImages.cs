namespace Werkbank.Sandbox;

/// <summary>
/// The sandbox images (plan.md, section 6), built with <c>docker compose --profile sandbox build</c>.
/// Names and tag must match docker-compose.yml (architecture test); the tag is bumped with every Dockerfile change.
/// </summary>
public static class SandboxImages
{
    public const string Tag = "1";

    public const string BuildCommand = "docker compose --profile sandbox build";

    public static string Dotnet { get; } = $"werkbank/sandbox-dotnet:{Tag}";

    public static string Python { get; } = $"werkbank/sandbox-python:{Tag}";

    public static string Node { get; } = $"werkbank/sandbox-node:{Tag}";

    public static IReadOnlyList<string> All { get; } = [Dotnet, Python, Node];
}
