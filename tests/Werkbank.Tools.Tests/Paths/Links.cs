using System.Runtime.InteropServices;
using System.Text;

using Microsoft.Win32.SafeHandles;

namespace Werkbank.Tools.Tests.Paths;

/// <summary>
/// Creates links for the attack tests. Symlinks need a privilege on Windows (developer mode or admin); junctions do
/// not, so directory links fall back to a junction there.
/// </summary>
internal static partial class Links
{
    private const uint GenericWrite = 0x40000000;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint SetReparsePoint = 0x000900A4;
    private const uint MountPointTag = 0xA0000003;

    /// <summary>A link to a directory: a symlink, or on Windows without the privilege a junction (absolute target).</summary>
    public static void Directory(string link, string target)
    {
        if (TrySymlink(link, target, directory: true))
        {
            return;
        }

        Junction(link, Path.GetFullPath(target, Path.GetDirectoryName(link)!));
    }

    /// <summary>A symlink; skips the test if the system does not allow it.</summary>
    public static void Symlink(string link, string target, bool directory)
    {
        if (!TrySymlink(link, target, directory))
        {
            Assert.Skip("Symlinks brauchen unter Windows den Entwicklermodus oder Adminrechte.");
        }
    }

    /// <summary>The 8.3 name of an existing path, or null if the volume has none.</summary>
    public static string? ShortName(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var buffer = new char[32_768];
        var length = GetShortPathName(path, ref buffer[0], (uint)buffer.Length);
        var shortPath = length == 0 ? path : new string(buffer, 0, (int)length);
        var name = Path.GetFileName(shortPath);
        return string.Equals(name, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase) ? null : name;
    }

    /// <summary>A FIFO (named pipe); Linux only.</summary>
    public static void Fifo(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "FIFOs gibt es im Dateisystem nur unter Linux.");
        if (MakeFifo(path, Convert.ToInt32("644", 8)) != 0)
        {
            throw new IOException($"mkfifo {path}: errno {Marshal.GetLastPInvokeError()}");
        }
    }

    private static bool TrySymlink(string link, string target, bool directory)
    {
        try
        {
            if (directory)
            {
                System.IO.Directory.CreateSymbolicLink(link, target);
            }
            else
            {
                File.CreateSymbolicLink(link, target);
            }

            return true;
        }
        catch (Exception exception) when (OperatingSystem.IsWindows() && exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void Junction(string link, string target)
    {
        System.IO.Directory.CreateDirectory(link);
        var substitute = Encoding.Unicode.GetBytes(@"\??\" + target);
        var print = Encoding.Unicode.GetBytes(target);
        using var data = new MemoryStream();
        using (var writer = new BinaryWriter(data, Encoding.Unicode, leaveOpen: true))
        {
            writer.Write(MountPointTag);
            writer.Write((ushort)(8 + substitute.Length + 2 + print.Length + 2));
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)substitute.Length);
            writer.Write((ushort)(substitute.Length + 2));
            writer.Write((ushort)print.Length);
            writer.Write(substitute);
            writer.Write((ushort)0);
            writer.Write(print);
            writer.Write((ushort)0);
        }

        using var handle = CreateFile(link, GenericWrite, 0, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            throw new IOException($"Junction {link}: Fehler {Marshal.GetLastPInvokeError()}");
        }

        var buffer = data.ToArray();
        if (!DeviceIoControl(handle, SetReparsePoint, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new IOException($"Junction {link}: Fehler {Marshal.GetLastPInvokeError()}");
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, uint inputSize, IntPtr output, uint outputSize, out uint returned, IntPtr overlapped);

    [LibraryImport("libc", EntryPoint = "mkfifo", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MakeFifo(string path, int mode);

    [LibraryImport("kernel32.dll", EntryPoint = "GetShortPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetShortPathName(string longPath, ref char buffer, uint length);
}
