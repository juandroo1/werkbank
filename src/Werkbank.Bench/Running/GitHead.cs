namespace Werkbank.Bench.Running;

/// <summary>
/// The commit of the Werkbank repository the bench runs from, for <c>run.json</c>. Read from the files in
/// <c>.git</c>: no git process on the host (CLAUDE.md, security rules).
/// </summary>
public static class GitHead
{
    /// <returns>The commit hash, or null if it cannot be read.</returns>
    public static string? Read(string startDirectory)
    {
        try
        {
            for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
            {
                var git = Path.Join(directory.FullName, ".git");
                if (!Directory.Exists(git))
                {
                    continue;
                }

                var head = File.ReadAllText(Path.Join(git, "HEAD")).Trim();
                if (!head.StartsWith("ref: ", StringComparison.Ordinal))
                {
                    return IsHash(head) ? head : null;
                }

                var reference = head["ref: ".Length..];
                var loose = Path.Join(git, reference);
                if (File.Exists(loose))
                {
                    var hash = File.ReadAllText(loose).Trim();
                    return IsHash(hash) ? hash : null;
                }

                var packed = Path.Join(git, "packed-refs");
                return File.Exists(packed)
                    ? File.ReadLines(packed)
                        .Select(line => line.Split(' '))
                        .Where(parts => parts.Length == 2 && parts[1] == reference && IsHash(parts[0]))
                        .Select(parts => parts[0])
                        .FirstOrDefault()
                    : null;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without the commit the results are still useful.
        }

        return null;
    }

    private static bool IsHash(string value) => value.Length is 40 or 64 && value.All(Uri.IsHexDigit);
}
