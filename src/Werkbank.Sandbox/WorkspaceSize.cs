using System.Globalization;

namespace Werkbank.Sandbox;

/// <summary>Size of the workspace, measured on the host: all files, links not followed.</summary>
public static class WorkspaceSize
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
    };

    public static long Measure(string root)
    {
        long total = 0;
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", Options))
        {
            try
            {
                total += file.Length;
            }
            catch (IOException)
            {
                // Deleted while measuring.
            }
        }

        return total;
    }

    /// <summary>For messages: "2 GB", "512 MB", "1.5 GB".</summary>
    public static string Format(long bytes)
    {
        const double MB = 1024 * 1024, GB = MB * 1024;
        return bytes >= GB
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / GB:0.#} GB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / MB:0.#} MB");
    }
}
