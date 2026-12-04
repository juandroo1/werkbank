using Werkbank.Tools.Paths;

namespace Werkbank.Permissions.Tests;

/// <summary>A temporary workspace and a home directory next to it, deleted without following links.</summary>
public sealed class TestWorkspace : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("werkbank-permissions-");

    public TestWorkspace()
    {
        Root = Directory.CreateDirectory(Path.Join(directory.FullName, "ws")).FullName;
        Home = Directory.CreateDirectory(Path.Join(directory.FullName, "home")).FullName;
        Guard = new PathGuard(Root);
    }

    public string Root { get; }

    public string Home { get; }

    public PathGuard Guard { get; }

    public string UserFile => Path.Join(Home, "settings.json");

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public string Write(string relativePath, string content)
    {
        var full = Path.Join(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public void WriteUserFile(string content) => File.WriteAllText(UserFile, content);

    public LoadedRules Load() => RuleFiles.Load(UserFile, Guard);

    public void Dispose() => DeleteTree(directory);

    private static void DeleteTree(DirectoryInfo current)
    {
        foreach (var entry in current.EnumerateFileSystemInfos())
        {
            var isLink = entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
            if (entry is DirectoryInfo child && !isLink)
            {
                DeleteTree(child);
            }
            else
            {
                entry.Delete();
            }
        }

        current.Delete();
    }
}
