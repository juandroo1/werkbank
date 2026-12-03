namespace Werkbank.Core.Processes;

/// <summary>
/// A program Werkbank may start on the host. There are exactly two (CLAUDE.md, security rules): <c>docker</c> for the
/// sandboxes and <c>claude</c> for the subscription backend. Commands of the model never run on the host.
/// </summary>
public sealed class HostExecutable
{
    private HostExecutable(string name, string fileName)
    {
        Name = name;
        FileName = fileName;
    }

    /// <summary>The Docker CLI, found on the PATH.</summary>
    public static HostExecutable Docker { get; } = new("docker", "docker");

    /// <summary>Short name for messages: docker or claude.</summary>
    public string Name { get; }

    /// <summary>File name or path that is started.</summary>
    public string FileName { get; }

    /// <summary>The Claude Code CLI; <paramref name="path"/> is <c>WERKBANK_CLAUDE_EXECUTABLE</c> (a name on the PATH or a path).</summary>
    public static HostExecutable Claude(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Der Pfad der Claude-Code-CLI ist leer.", nameof(path));
        }

        return new HostExecutable("claude", path.Trim());
    }

    public override string ToString() => FileName;
}
