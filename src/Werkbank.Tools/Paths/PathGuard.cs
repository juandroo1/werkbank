namespace Werkbank.Tools.Paths;

public enum PathAccess
{
    Read,

    /// <summary>Changing tools; <c>.git/</c> and <c>.werkbank/</c> are closed to them in every mode (spec AK-2.6).</summary>
    Write,
}

/// <summary>A path the guard refused; the message goes to the model as a tool error.</summary>
public sealed class PathGuardException(string message) : Exception(message);

/// <summary>A checked path in the workspace.</summary>
/// <param name="FullPath">Canonical path on the host: links resolved, long names, inside the workspace.</param>
/// <param name="RelativePath">Path relative to the workspace with <c>/</c>; empty for the workspace itself.</param>
public sealed record WorkspacePath(string FullPath, string RelativePath);

/// <summary>An open file whose real path was checked after opening.</summary>
public sealed class GuardedFile(WorkspacePath path, FileStream stream) : IDisposable
{
    public WorkspacePath Path { get; } = path;

    public FileStream Stream { get; } = stream;

    public void Dispose() => Stream.Dispose();
}

/// <summary>
/// Keeps every file access of the tools inside the workspace (spec AK-2.5, AK-2.6; plan.md, section 4). A path is
/// resolved to its canonical form and every component is checked for links: a link may only point into the
/// workspace, a link whose target cannot be determined (e.g. a symlink created in the sandbox, seen from Windows) is
/// refused. The check runs on every access, because <c>run_command</c> can create links during the session, and again
/// on the open handle, against a component being swapped for a link in between.
/// </summary>
public sealed class PathGuard
{
    /// <summary>Where the workspace is mounted in the sandbox; the model sees this path in <c>run_command</c>.</summary>
    public const string SandboxRoot = "/workspace";

    private const int MaxLinks = 40;

    private static readonly string[] ProtectedNames = [".git", ".werkbank"];

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    // Windows and macOS file systems ignore case by default; Linux does not.
    private static readonly StringComparison PathComparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private readonly string rootWithSeparator;

    /// <exception cref="DirectoryNotFoundException">The workspace does not exist.</exception>
    /// <exception cref="PlatformNotSupportedException">Neither Windows nor Linux.</exception>
    public PathGuard(string workspaceRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("Werkbank läuft unter Windows und Linux.");
        }

        var full = Path.GetFullPath(workspaceRoot);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException($"Workspace {full} existiert nicht.");
        }

        Root = Path.TrimEndingDirectorySeparator(ResolveLinks(NativePaths.LongPath(full), 0));
        rootWithSeparator = Path.EndsInDirectorySeparator(Root) ? Root : Root + Path.DirectorySeparatorChar;
    }

    /// <summary>Canonical path of the workspace.</summary>
    public string Root { get; }

    /// <summary>Test hook: runs between the check and the open, to swap a component for a link.</summary>
    internal Action<string>? BeforeOpen { get; set; }

    /// <summary>Checks a path from the model: relative to the workspace, absolute inside it, or under <c>/workspace</c>.</summary>
    /// <exception cref="PathGuardException">The path is invalid, outside the workspace or protected.</exception>
    public WorkspacePath Resolve(string path, PathAccess access)
    {
        CheckSyntax(path);

        var full = Path.GetFullPath(WithoutSandboxRoot(path), Root);
        if (!IsInside(full))
        {
            throw Denied(path, "is outside the workspace.");
        }

        var resolved = Relative(Canonicalize(full, path, 0));
        if (access == PathAccess.Write && IsProtected(resolved.RelativePath))
        {
            throw Denied(path, "is inside .git/ or .werkbank/, which no tool may change.");
        }

        return resolved;
    }

    /// <summary>Opens an existing file for reading and checks the path of the open handle.</summary>
    /// <exception cref="PathGuardException">Refused, before or after opening.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public GuardedFile OpenRead(string path)
    {
        var resolved = Resolve(path, PathAccess.Read);
        RefuseDirectory(path, resolved);
        BeforeOpen?.Invoke(resolved.FullPath);

        var stream = NativePaths.OpenExisting(resolved.FullPath, FileAccess.Read) ?? throw NotRegular(path);
        Verify(path, stream, PathAccess.Read, created: false);
        return new GuardedFile(resolved, stream);
    }

    /// <summary>
    /// Opens a file for writing, empty: an existing file is truncated only after the check of the open handle; a new
    /// file and missing directories are created and checked one by one.
    /// </summary>
    /// <exception cref="PathGuardException">Refused, before or after opening.</exception>
    public GuardedFile OpenWrite(string path)
    {
        var resolved = Resolve(path, PathAccess.Write);
        RefuseDirectory(path, resolved);
        CreateParents(path, resolved);
        BeforeOpen?.Invoke(resolved.FullPath);

        FileStream stream;
        var created = false;
        try
        {
            stream = new FileStream(resolved.FullPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            created = true;
        }
        catch (IOException) when (File.Exists(resolved.FullPath))
        {
            stream = NativePaths.OpenExisting(resolved.FullPath, FileAccess.Write) ?? throw NotRegular(path);
        }

        Verify(path, stream, PathAccess.Write, created);
        stream.SetLength(0);
        return new GuardedFile(resolved, stream);
    }

    private static void CheckSyntax(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw Invalid(path, "it is empty");
        }

        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw Invalid(path, "it contains a NUL character");
        }

        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            throw Invalid(path, "UNC and device paths are not allowed");
        }

        var colon = path.IndexOf(':', StringComparison.Ordinal);
        var drive = colon == 1 && char.IsAsciiLetter(path[0]) && path.Length > 2 && path[2] is '\\' or '/';
        if (colon >= 0 && (!drive || path.IndexOf(':', 2) >= 0))
        {
            throw Invalid(path, "alternate data streams and drive-relative paths are not allowed");
        }

        foreach (var component in path[(drive ? 3 : 0)..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (component is "." or "..")
            {
                continue;
            }

            if (component.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0)
            {
                throw Invalid(path, "wildcards and the characters \" < > | are not allowed");
            }

            if (component.EndsWith('.') || component.EndsWith(' '))
            {
                throw Invalid(path, "a path component must not end with a dot or a space");
            }

            var stem = component.Split('.')[0].TrimEnd();
            if (ReservedWindowsNames.Contains(stem))
            {
                throw Invalid(path, $"\"{stem}\" is a reserved device name on Windows");
            }
        }
    }

    private static string WithoutSandboxRoot(string path) =>
        path == SandboxRoot ? "."
        : path.StartsWith(SandboxRoot + "/", StringComparison.Ordinal) ? path[(SandboxRoot.Length + 1)..]
        : path;

    /// <summary>
    /// Walks the path from the workspace root: existing components get their real name, links are followed only
    /// into the workspace. What does not exist yet is appended unchanged (it cannot be a link).
    /// </summary>
    private string Canonicalize(string full, string input, int depth)
    {
        var parts = full.Length <= Root.Length ? [] : full[rootWithSeparator.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var current = Root;
        for (var index = 0; index < parts.Length; index++)
        {
            var next = Path.Join(current, parts[index]);
            var info = new FileInfo(next);
            if ((int)info.Attributes == -1)
            {
                return Path.Join([current, .. parts[index..]]);
            }

            if (info.LinkTarget is { } target)
            {
                if (depth >= MaxLinks)
                {
                    throw Denied(input, "goes through too many links.");
                }

                var targetFull = Path.GetFullPath(target, current);
                if (!IsInside(targetFull))
                {
                    throw Denied(input, "goes through a link that points outside the workspace.");
                }

                return Canonicalize(Path.Join([targetFull, .. parts[(index + 1)..]]), input, depth + 1);
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw Denied(input, "goes through a link whose target cannot be determined (for example a symlink created in the sandbox, seen from Windows).");
            }

            current = Path.Join(current, Path.GetFileName(NativePaths.LongPath(next)));
        }

        return current;
    }

    /// <summary>Resolves every link in an absolute path, wherever it points (for the workspace root itself).</summary>
    private static string ResolveLinks(string full, int depth)
    {
        var root = Path.GetPathRoot(full)!;
        var parts = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var current = root;
        for (var index = 0; index < parts.Length; index++)
        {
            var next = Path.Join(current, parts[index]);
            if (new FileInfo(next).LinkTarget is { } target)
            {
                if (depth >= MaxLinks)
                {
                    throw new IOException($"Zu viele Links im Pfad des Workspace: {full}");
                }

                return ResolveLinks(NativePaths.LongPath(Path.GetFullPath(Path.Join([Path.GetFullPath(target, current), .. parts[(index + 1)..]]))), depth + 1);
            }

            current = next;
        }

        return current;
    }

    private void CreateParents(string input, WorkspacePath resolved)
    {
        var missing = new Stack<string>();
        for (var directory = Path.GetDirectoryName(resolved.FullPath); directory is not null && IsInside(directory) && !Directory.Exists(directory); directory = Path.GetDirectoryName(directory))
        {
            missing.Push(directory);
        }

        foreach (var directory in missing)
        {
            Directory.CreateDirectory(directory);

            // The directory may have been replaced by a link in the meantime.
            if (!string.Equals(Resolve(directory, PathAccess.Write).FullPath, directory, PathComparison))
            {
                throw Denied(input, "changed while it was opened.");
            }
        }
    }

    /// <summary>Checks the path the open handle really has; a file created for a refused path is deleted again.</summary>
    private void Verify(string input, FileStream stream, PathAccess access, bool created)
    {
        if (!stream.CanSeek)
        {
            stream.Dispose();
            throw NotRegular(input);
        }

        var actual = NativePaths.PathOfHandle(stream.SafeFileHandle);
        var allowed = actual is not null && IsInside(actual) && (access == PathAccess.Read || !IsProtected(Relative(actual).RelativePath));
        if (allowed)
        {
            return;
        }

        stream.Dispose();
        if (created && actual is not null)
        {
            File.Delete(actual);
        }

        throw Denied(input, "changed while it was opened.");
    }

    private static void RefuseDirectory(string input, WorkspacePath resolved)
    {
        if (Directory.Exists(resolved.FullPath))
        {
            throw Invalid(input, "it is a directory, not a file");
        }
    }

    private bool IsInside(string full) =>
        string.Equals(Path.TrimEndingDirectorySeparator(full), Root, PathComparison)
        || full.StartsWith(rootWithSeparator, PathComparison);

    private WorkspacePath Relative(string full)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(full);
        var relative = trimmed.Length <= Root.Length ? "" : trimmed[rootWithSeparator.Length..];
        return new WorkspacePath(trimmed, relative.Replace(Path.DirectorySeparatorChar, '/'));
    }

    private static bool IsProtected(string relative) =>
        relative.Split('/').Any(component => ProtectedNames.Contains(component, StringComparer.OrdinalIgnoreCase));

    private static PathGuardException Denied(string path, string reason) => new($"Access denied: \"{path}\" {reason}");

    private static PathGuardException NotRegular(string path) => Denied(path, "is not a regular file.");

    private static PathGuardException Invalid(string path, string reason) => new($"Invalid path \"{path}\": {reason}.");
}
