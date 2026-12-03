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

    /// <summary>
    /// Opens an existing file. On Linux without blocking: opening a FIFO waits for the other side, and a FIFO created
    /// in the sandbox would hang the session; .NET reports it like an empty file. The caller refuses anything that is
    /// not a regular file (<see cref="FileStream.CanSeek"/> false). Returns null if Linux refuses at once because the
    /// file is a FIFO without a reader (only when writing).
    /// </summary>
    public static FileStream? OpenExisting(string path, FileAccess access)
    {
        if (!OperatingSystem.IsLinux())
        {
            return new FileStream(path, FileMode.Open, access, access == FileAccess.Read ? FileShare.ReadWrite : FileShare.Read);
        }

        const int ReadOnly = 0, WriteOnly = 1, NonBlocking = 0x800, CloseOnExec = 0x80000;
        const int NoEntry = 2, NoDeviceOrAddress = 6, PermissionDenied = 13;
        var descriptor = Open(path, (access == FileAccess.Read ? ReadOnly : WriteOnly) | NonBlocking | CloseOnExec);
        if (descriptor < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            return error switch
            {
                NoEntry => throw new FileNotFoundException($"Could not find file '{path}'.", path),
                NoDeviceOrAddress => null,
                PermissionDenied => throw new UnauthorizedAccessException($"Access to the path '{path}' is denied."),
                _ => throw new IOException($"open {path}: errno {error}"),
            };
        }

        return new FileStream(new SafeFileHandle(descriptor, ownsHandle: true), access, bufferSize: 4096);
    }

    internal static string StripWindowsPrefix(string path) =>
        path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + path[8..]
        : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..]
        : path;

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, int flags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, ref char buffer, uint length, uint flags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetLongPathName(string shortPath, ref char buffer, uint length);
}
