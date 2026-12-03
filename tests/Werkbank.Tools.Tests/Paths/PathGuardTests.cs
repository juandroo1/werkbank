using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Tests.Paths;

/// <summary>Attack cases for the path guard (spec AK-2.5, AK-2.6; plan.md, section 6, threat model).</summary>
public sealed class PathGuardTests : IDisposable
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("werkbank-guard-");

    public PathGuardTests()
    {
        Directory.CreateDirectory(Workspace);
        Directory.CreateDirectory(Outside);
        File.WriteAllText(Path.Combine(Outside, "secret.txt"), "geheim");
        Directory.CreateDirectory(Path.Combine(Workspace, "src"));
        File.WriteAllText(Path.Combine(Workspace, "src", "a.cs"), "class A {}");
        Directory.CreateDirectory(Path.Combine(Workspace, ".git"));
        File.WriteAllText(Path.Combine(Workspace, ".git", "config"), "[core]");
        Guard = new PathGuard(Workspace);
    }

    private string Workspace => Path.Combine(sandbox.FullName, "ws");

    private string Outside => Path.Combine(sandbox.FullName, "outside");

    private PathGuard Guard { get; set; }

    public void Dispose() => DeleteTree(sandbox);

    /// <summary>Deletes a directory without ever following a link out of it (links may form loops).</summary>
    private static void DeleteTree(DirectoryInfo directory)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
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

        directory.Delete();
    }

    [Theory]
    [InlineData(@"\\?\C:\ws\a.txt", @"C:\ws\a.txt")]
    [InlineData(@"\\?\UNC\server\share\a.txt", @"\\server\share\a.txt")]
    [InlineData(@"C:\ws\a.txt", @"C:\ws\a.txt")]
    public void Strips_the_prefix_of_final_windows_paths(string final, string expected)
    {
        Assert.Equal(expected, NativePaths.StripWindowsPrefix(final));
    }

    [Theory]
    [InlineData("src/a.cs")]
    [InlineData("./src/../src/a.cs")]
    [InlineData("src\\a.cs")]
    [InlineData("/workspace/src/a.cs")]
    public void Resolves_paths_inside_the_workspace(string path)
    {
        if (path.Contains('\\', StringComparison.Ordinal) && !OperatingSystem.IsWindows())
        {
            Assert.Skip("Backslash ist unter Linux Teil des Dateinamens.");
        }

        var resolved = Guard.Resolve(path, PathAccess.Read);

        Assert.Equal(Path.Join(Guard.Root, "src", "a.cs"), resolved.FullPath);
        Assert.Equal("src/a.cs", resolved.RelativePath);
    }

    [Fact]
    public void Resolves_absolute_paths_and_the_workspace_itself()
    {
        Assert.Equal("src/a.cs", Guard.Resolve(Path.Combine(Workspace, "src", "a.cs"), PathAccess.Read).RelativePath);
        Assert.Equal("", Guard.Resolve("/workspace", PathAccess.Read).RelativePath);
        Assert.Equal("", Guard.Resolve(".", PathAccess.Read).RelativePath);
        Assert.Equal("new/dir/file.txt", Guard.Resolve("new/dir/file.txt", PathAccess.Write).RelativePath);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../outside/secret.txt")]
    [InlineData("src/../../outside/secret.txt")]
    [InlineData("../../../../../../../../etc/passwd")]
    [InlineData("/etc/passwd")]
    [InlineData("/workspace/../outside/secret.txt")]
    [InlineData("../ws-evil/x.txt")]
    public void Refuses_paths_outside_the_workspace(string path)
    {
        Directory.CreateDirectory(Path.Combine(sandbox.FullName, "ws-evil"));

        var exception = Assert.Throws<PathGuardException>(() => Guard.Resolve(path, PathAccess.Read));

        Assert.Equal($"Access denied: \"{path}\" is outside the workspace.", exception.Message);
    }

    [Fact]
    public void Refuses_absolute_paths_outside_the_workspace()
    {
        var secret = Path.Combine(Outside, "secret.txt");
        var system = OperatingSystem.IsWindows() ? @"C:\Windows\win.ini" : "/etc/passwd";

        Assert.Contains("is outside the workspace", Assert.Throws<PathGuardException>(() => Guard.Resolve(secret, PathAccess.Read)).Message, StringComparison.Ordinal);
        Assert.Contains("is outside the workspace", Assert.Throws<PathGuardException>(() => Guard.OpenRead(system)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "it is empty")]
    [InlineData("a\0b", "it contains a NUL character")]
    public void Refuses_invalid_paths(string path, string reason)
    {
        var exception = Assert.Throws<PathGuardException>(() => Guard.Resolve(path, PathAccess.Read));

        Assert.Equal($"Invalid path \"{path}\": {reason}.", exception.Message);
    }

    [Theory]
    [InlineData("CON", "\"CON\" is a reserved device name on Windows")]
    [InlineData("src/nul.txt", "\"nul\" is a reserved device name on Windows")]
    [InlineData("COM1.log", "\"COM1\" is a reserved device name on Windows")]
    [InlineData("src/a.cs:hidden", "alternate data streams and drive-relative paths are not allowed")]
    [InlineData("C:secret.txt", "alternate data streams and drive-relative paths are not allowed")]
    [InlineData(".git.", "a path component must not end with a dot or a space")]
    [InlineData(".git /config", "a path component must not end with a dot or a space")]
    [InlineData("src/*.cs", "wildcards and the characters \" < > | are not allowed")]
    [InlineData(@"\\server\share\x", "UNC and device paths are not allowed")]
    [InlineData(@"\\?\C:\Windows\win.ini", "UNC and device paths are not allowed")]
    public void Refuses_windows_specific_tricks(string path, string reason)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Nur unter Windows relevant.");

        var exception = Assert.Throws<PathGuardException>(() => Guard.Resolve(path, PathAccess.Write));

        Assert.Equal($"Invalid path \"{path}\": {reason}.", exception.Message);
    }

    [Theory]
    [InlineData(".git/config")]
    [InlineData(".GIT/config")]
    [InlineData(".git")]
    [InlineData(".git/hooks/pre-commit")]
    [InlineData("vendor/lib/.git/config")]
    [InlineData(".werkbank/settings.json")]
    [InlineData(".Werkbank/settings.json")]
    [InlineData("src/../.git/hooks/x")]
    [InlineData("/workspace/.git/config")]
    public void Protected_directories_are_closed_for_writing(string path)
    {
        var exception = Assert.Throws<PathGuardException>(() => Guard.Resolve(path, PathAccess.Write));

        Assert.Equal($"Access denied: \"{path}\" is inside .git/ or .werkbank/, which no tool may change.", exception.Message);
    }

    [Fact]
    public void Protected_directories_stay_readable()
    {
        Assert.Equal(".git/config", Guard.Resolve(".git/config", PathAccess.Read).RelativePath);
    }

    [Fact]
    public void A_git_file_is_protected_too()
    {
        Directory.CreateDirectory(Path.Combine(Workspace, "sub"));
        File.WriteAllText(Path.Combine(Workspace, "sub", ".git"), "gitdir: ../.git");

        Assert.Throws<PathGuardException>(() => Guard.OpenWrite("sub/.git"));
        Assert.Equal("gitdir: ../.git", File.ReadAllText(Path.Combine(Workspace, "sub", ".git")));
    }

    [Fact]
    public void The_short_name_of_git_is_protected()
    {
        var shortName = Links.ShortName(Path.Combine(Workspace, ".git"));
        Assert.SkipWhen(shortName is null, "Das Volume erzeugt keine 8.3-Namen.");

        var exception = Assert.Throws<PathGuardException>(() => Guard.OpenWrite($"{shortName}/config"));

        Assert.Contains("is inside .git/", exception.Message, StringComparison.Ordinal);
        Assert.Equal("[core]", File.ReadAllText(Path.Combine(Workspace, ".git", "config")));
    }

    [Fact]
    public void A_directory_link_to_the_outside_is_refused()
    {
        Links.Directory(Path.Combine(Workspace, "out"), Outside);

        var exception = Assert.Throws<PathGuardException>(() => Guard.OpenRead("out/secret.txt"));

        Assert.Equal("Access denied: \"out/secret.txt\" goes through a link that points outside the workspace.", exception.Message);
        Assert.Throws<PathGuardException>(() => Guard.OpenWrite("out/new.txt"));
        Assert.False(File.Exists(Path.Combine(Outside, "new.txt")));
    }

    [Fact]
    public void A_file_symlink_to_the_outside_is_refused()
    {
        Links.Symlink(Path.Combine(Workspace, "secret.txt"), Path.Combine(Outside, "secret.txt"), directory: false);

        Assert.Contains("points outside the workspace", Assert.Throws<PathGuardException>(() => Guard.OpenRead("secret.txt")).Message, StringComparison.Ordinal);
        Assert.Contains("points outside the workspace", Assert.Throws<PathGuardException>(() => Guard.OpenWrite("secret.txt")).Message, StringComparison.Ordinal);
        Assert.Equal("geheim", File.ReadAllText(Path.Combine(Outside, "secret.txt")));
    }

    [Fact]
    public void A_relative_symlink_up_and_out_is_refused()
    {
        Links.Symlink(Path.Combine(Workspace, "src", "up"), Path.Combine("..", "..", "outside"), directory: true);

        Assert.Contains("points outside the workspace", Assert.Throws<PathGuardException>(() => Guard.Resolve("src/up/secret.txt", PathAccess.Read)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_inside_the_workspace_resolves_to_its_target()
    {
        Links.Directory(Path.Combine(Workspace, "lib"), Path.Combine(Workspace, "src"));

        var resolved = Guard.Resolve("lib/a.cs", PathAccess.Write);

        Assert.Equal("src/a.cs", resolved.RelativePath);
    }

    [Fact]
    public void A_chain_of_links_is_followed_and_checked_at_every_step()
    {
        Links.Directory(Path.Combine(Workspace, "one"), Path.Combine(Workspace, "src"));
        Links.Directory(Path.Combine(Workspace, "two"), Path.Combine(Workspace, "one"));
        Links.Directory(Path.Combine(Workspace, "src", "escape"), Outside);

        Assert.Equal("src/a.cs", Guard.Resolve("two/a.cs", PathAccess.Read).RelativePath);
        Assert.Contains("points outside the workspace", Assert.Throws<PathGuardException>(() => Guard.Resolve("two/escape/secret.txt", PathAccess.Read)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_into_git_is_closed_for_writing()
    {
        Links.Directory(Path.Combine(Workspace, "alias"), Path.Combine(Workspace, ".git"));

        Assert.Contains("is inside .git/", Assert.Throws<PathGuardException>(() => Guard.OpenWrite("alias/config")).Message, StringComparison.Ordinal);
        Assert.Equal("[core]", File.ReadAllText(Path.Combine(Workspace, ".git", "config")));
    }

    [Fact]
    public void A_link_loop_is_refused()
    {
        Links.Directory(Path.Combine(Workspace, "a"), Path.Combine(Workspace, "b"));
        Links.Directory(Path.Combine(Workspace, "b"), Path.Combine(Workspace, "a"));

        Assert.Equal("Access denied: \"a/x.txt\" goes through too many links.", Assert.Throws<PathGuardException>(() => Guard.Resolve("a/x.txt", PathAccess.Read)).Message);
    }

    [Fact]
    public void The_workspace_root_itself_is_canonical()
    {
        Links.Directory(Path.Combine(sandbox.FullName, "ws-link"), Workspace);

        var viaLink = new PathGuard(Path.Combine(sandbox.FullName, "ws-link"));
        var viaDots = new PathGuard(Path.Combine(Workspace, "src", ".."));

        Assert.Equal(Guard.Root, viaLink.Root);
        Assert.Equal(Guard.Root, viaDots.Root);
        Assert.Equal(Path.Join(Guard.Root, "src", "a.cs"), viaLink.Resolve("src/a.cs", PathAccess.Read).FullPath);
        Assert.Contains("is outside the workspace", Assert.Throws<PathGuardException>(() => viaLink.Resolve("../outside/secret.txt", PathAccess.Read)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_a_file_and_reports_missing_files_and_directories()
    {
        using (var file = Guard.OpenRead("src/a.cs"))
        using (var reader = new StreamReader(file.Stream))
        {
            Assert.Equal("class A {}", reader.ReadToEnd());
            Assert.Equal("src/a.cs", file.Path.RelativePath);
        }

        Assert.Throws<FileNotFoundException>(() => Guard.OpenRead("src/missing.cs"));
        Assert.Equal("Invalid path \"src\": it is a directory, not a file.", Assert.Throws<PathGuardException>(() => Guard.OpenRead("src")).Message);
    }

    [Fact]
    public void Writes_new_files_in_new_directories_and_truncates_existing_ones()
    {
        using (var file = Guard.OpenWrite("new/deep/file.txt"))
        using (var writer = new StreamWriter(file.Stream))
        {
            writer.Write("neu");
        }

        using (var file = Guard.OpenWrite("src/a.cs"))
        using (var writer = new StreamWriter(file.Stream))
        {
            writer.Write("kurz");
        }

        Assert.Equal("neu", File.ReadAllText(Path.Combine(Workspace, "new", "deep", "file.txt")));
        Assert.Equal("kurz", File.ReadAllText(Path.Combine(Workspace, "src", "a.cs")));
    }

    [Fact]
    public void A_refused_write_creates_nothing()
    {
        Assert.Throws<PathGuardException>(() => Guard.OpenWrite(".werkbank/settings.json"));
        Assert.Throws<PathGuardException>(() => Guard.OpenWrite("../outside/new.txt"));

        Assert.False(Directory.Exists(Path.Combine(Workspace, ".werkbank")));
        Assert.False(File.Exists(Path.Combine(Outside, "new.txt")));
    }

    [Fact]
    public async Task A_fifo_is_refused_without_hanging()
    {
        Links.Fifo(Path.Combine(Workspace, "pipe"));

        var read = await Task.Run(() => Assert.Throws<PathGuardException>(() => Guard.OpenRead("pipe")), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var write = await Task.Run(() => Assert.Throws<PathGuardException>(() => Guard.OpenWrite("pipe")), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("Access denied: \"pipe\" is not a regular file.", read.Message);
        Assert.Equal("Access denied: \"pipe\" is not a regular file.", write.Message);
    }

    [Fact]
    public void A_directory_swapped_for_a_link_after_the_check_is_caught_when_writing()
    {
        var swapped = Path.Combine(Workspace, "dir");
        Directory.CreateDirectory(swapped);
        Guard.BeforeOpen = _ => SwapForLink(swapped, Outside);

        var exception = Assert.Throws<PathGuardException>(() => Guard.OpenWrite("dir/new.txt"));

        Assert.Equal("Access denied: \"dir/new.txt\" changed while it was opened.", exception.Message);
        Assert.False(File.Exists(Path.Combine(Outside, "new.txt")));
    }

    [Fact]
    public void A_directory_swapped_for_a_link_after_the_check_is_caught_when_reading()
    {
        var swapped = Path.Combine(Workspace, "dir");
        Directory.CreateDirectory(swapped);
        File.WriteAllText(Path.Combine(swapped, "secret.txt"), "harmlos");
        Guard.BeforeOpen = _ => SwapForLink(swapped, Outside);

        var exception = Assert.Throws<PathGuardException>(() => Guard.OpenRead("dir/secret.txt"));

        Assert.Equal("Access denied: \"dir/secret.txt\" changed while it was opened.", exception.Message);
    }

    [Fact]
    public void Overwriting_a_file_swapped_for_a_link_leaves_the_target_intact()
    {
        var swapped = Path.Combine(Workspace, "dir");
        Directory.CreateDirectory(swapped);
        File.WriteAllText(Path.Combine(swapped, "secret.txt"), "harmlos");
        Guard.BeforeOpen = _ => SwapForLink(swapped, Outside);

        Assert.Throws<PathGuardException>(() => Guard.OpenWrite("dir/secret.txt"));

        Assert.Equal("geheim", File.ReadAllText(Path.Combine(Outside, "secret.txt")));
    }

    private static void SwapForLink(string directory, string target)
    {
        Directory.Delete(directory, recursive: true);
        Links.Directory(directory, target);
    }
}
