using System.Text;
using System.Text.Json;

using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Tests.Files;

/// <summary>A temporary workspace for the file tools, deleted without following links.</summary>
public sealed class TestWorkspace : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("werkbank-files-");

    public TestWorkspace()
    {
        Root = Path.Join(directory.FullName, "ws");
        Directory.CreateDirectory(Root);
        Guard = new PathGuard(Root);
    }

    public string Root { get; }

    public string Outside => directory.FullName;

    public PathGuard Guard { get; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public string Write(string relativePath, string content) => WriteBytes(relativePath, Encoding.UTF8.GetBytes(content));

    public string WriteBytes(string relativePath, byte[] content)
    {
        var full = Path.Join(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
        return full;
    }

    public static JsonElement Input(object value) => JsonSerializer.SerializeToElement(value);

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
