using System.Xml.Linq;

namespace Werkbank.Architecture.Tests;

/// <summary>Locates the repository root and reads its project and configuration files.</summary>
internal static class Repository
{
    public static DirectoryInfo Root { get; } = FindRoot();

    public static string PathOf(string relativePath) => Path.Combine(Root.FullName, relativePath);

    public static string ReadText(string relativePath) => File.ReadAllText(PathOf(relativePath)).ReplaceLineEndings("\n");

    public static XDocument ReadXml(string relativePath) => XDocument.Load(PathOf(relativePath));

    /// <summary>All project files below src/ and tests/, relative and with forward slashes.</summary>
    public static IReadOnlyList<string> ProjectFiles() =>
        new[] { "src", "tests" }
            .SelectMany(folder => Directory.EnumerateFiles(PathOf(folder), "*.csproj", SearchOption.AllDirectories))
            .Where(path => !IsBuildOutput(path))
            .Select(path => Path.GetRelativePath(Root.FullName, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static bool IsBuildOutput(string path)
    {
        var separator = Path.DirectorySeparatorChar;

        return path.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
            || path.Contains($"{separator}obj{separator}", StringComparison.Ordinal);
    }

    private static DirectoryInfo FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Werkbank.slnx")))
            {
                return directory;
            }
        }

        throw new InvalidOperationException("Repository root with Werkbank.slnx not found.");
    }
}
