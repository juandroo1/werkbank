using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

namespace Werkbank.Sandbox.Tests;

/// <summary>
/// Git in the sandbox does not report changes that are only CRLF line endings written by Git for Windows with
/// <c>core.autocrlf=true</c> (task 3.4, plan.md decision log), while real changes stay visible, also in files that
/// are committed with CRLF.
/// </summary>
[Trait("Category", "Docker")]
public sealed class LineEndingDockerTests : IAsyncDisposable
{
    private static readonly string[] Diff = ["diff", "--no-color", "--no-ext-diff", "--no-textconv", "HEAD"];

    private readonly DirectoryInfo workspace = Directory.CreateTempSubdirectory("werkbank-eol-");
    private Sandbox? sandbox;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        if (sandbox is not null)
        {
            await sandbox.DisposeAsync();
        }

        // Git writes its objects read-only; on Windows that blocks deleting them.
        foreach (var file in workspace.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        workspace.Delete(recursive: true);
    }

    [Fact]
    public async Task Crlf_written_by_the_host_is_no_change_but_a_real_change_is()
    {
        var box = await RepositoryAsync();

        var without = await box.GitAsync(["-c", "core.autocrlf=false", "status", "--porcelain"], Token);
        var status = await box.GitAsync(["status", "--porcelain"], Token);
        var unchanged = await box.GitAsync(Diff, Token);

        Assert.Equal(" M lf.txt\n", without.Stdout);
        Assert.Equal((0, "", ""), (status.ExitCode, status.Stdout, status.Stderr));
        Assert.Equal((0, "", ""), (unchanged.ExitCode, unchanged.Stdout, unchanged.Stderr));

        Write("lf.txt", "eins\r\nZWEI\r\ndrei\r\n");
        var changed = await box.GitAsync(Diff, Token);

        Assert.Equal("", changed.Stderr);
        Assert.Equal(["-zwei", "+ZWEI"], ChangedLines(changed.Stdout));
    }

    [Fact]
    public async Task A_file_committed_with_crlf_stays_as_it_is()
    {
        var box = await RepositoryAsync();

        var status = await box.GitAsync(["status", "--porcelain"], Token);
        Assert.Equal("", status.Stdout);

        Write("crlf.txt", "a\r\nB\r\n");
        var changed = await box.GitAsync(Diff, Token);

        Assert.Equal(["-b\r", "+B\r"], ChangedLines(changed.Stdout));
    }

    /// <summary>
    /// A repository made inside the sandbox: <c>lf.txt</c> committed with LF and checked out with CRLF, as Git for
    /// Windows does with <c>core.autocrlf=true</c>, then touched so git has to compare the content; <c>crlf.txt</c>
    /// committed with CRLF.
    /// </summary>
    private async Task<Sandbox> RepositoryAsync()
    {
        sandbox = await new SandboxManager(new ProcessRunner()).StartAsync(SessionId.New(), workspace.FullName, new SandboxOptions { Image = SandboxImages.Python }, Token);
        var result = await sandbox.RunAsync(
            "git init -q && printf 'eins\\nzwei\\ndrei\\n' > lf.txt && printf 'a\\r\\nb\\r\\n' > crlf.txt"
                + " && git -c core.autocrlf=false add lf.txt crlf.txt && git -c user.name=t -c user.email=t@example.com commit -qm init"
                + " && rm lf.txt && git -c core.autocrlf=true checkout -- lf.txt && git ls-files --eol",
            TimeSpan.FromSeconds(60),
            cancellationToken: Token);
        Assert.True(result is { Status: CommandStatus.Completed, ExitCode: 0 }, result.Output);
        Assert.Contains("i/crlf", result.Output, StringComparison.Ordinal);
        Assert.Contains("i/lf    w/crlf", result.Output, StringComparison.Ordinal);
        File.SetLastWriteTimeUtc(Path.Join(workspace.FullName, "lf.txt"), DateTime.UtcNow.AddMinutes(1));
        return sandbox;
    }

    private void Write(string name, string content) => File.WriteAllText(Path.Join(workspace.FullName, name), content);

    private static string[] ChangedLines(string diff) =>
        [.. diff.Split('\n').Where(line => line.Length > 1 && line[0] is '-' or '+' && !line.StartsWith("---", StringComparison.Ordinal) && !line.StartsWith("+++", StringComparison.Ordinal))];
}
