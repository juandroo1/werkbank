using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace Werkbank.Tools.Paths;

/// <summary>
/// What the operating system says about a path or an open handle: the long form of a Windows path (no 8.3 names)
/// and the path an open file really has. Windows and Linux only.
/// </summary>
internal static partial class NativePaths
{
    private const int MaxPath = 32_768;

    /// <summary>The path of the open file, with all links resolved; null if it cannot be determined.</summary>
    public static string? PathOfHandle(SafeFileHandle handle)
    {
        if (OperatingSystem.IsWindows())
        {
            var buffer = new char[MaxPath];
            var length = GetFinalPathNameByHandle(handle, ref buffer[0], (uint)buffer.Length, 0);
            return length is 0 or >= MaxPath ? null : StripWindowsPrefix(new string(buffer, 0, (int)length));
        }

        if (OperatingSystem.IsLinux())
        {
            var link = new FileInfo($"/proc/self/fd/{handle.DangerousGetHandle()}").LinkTarget;
            return link is null || link.EndsWith(" (deleted)", StringComparison.Ordinal) ? null : link;
        }

        throw new PlatformNotSupportedException("Werkbank läuft unter Windows und Linux.");
    }

    /// <summary>The long form of an existing Windows path (8.3 names such as <c>GIT~1</c> expanded); other systems unchanged.</summary>
    public static string LongPath(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return path;
        }

        var buffer = new char[MaxPath];
        var length = GetLongPathName(path, ref buffer[0], (uint)buffer.Length);
        return length is 0 or >= MaxPath ? path : new string(buffer, 0, (int)length);
    }

    internal static string StripWindowsPrefix(string path) =>
        path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + path[8..]
        : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..]
        : path;

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, ref char buffer, uint length, uint flags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetLongPathName(string shortPath, ref char buffer, uint length);
}
