using System.Collections.Concurrent;

namespace Werkbank.Tools.Files;

/// <summary>
/// Files read in this session, with the SHA-256 of their whole content at the time of reading (plan.md, section 4).
/// <c>edit_file</c> and <c>write_file</c> (task 2.3) only change files whose content has not changed since.
/// </summary>
public sealed class ReadTracker
{
    private readonly ConcurrentDictionary<string, string> hashes = new(StringComparer.Ordinal);

    /// <param name="relativePath">Canonical path relative to the workspace, as the path guard returns it.</param>
    /// <param name="sha256">Hex digest of the content.</param>
    public void Record(string relativePath, string sha256) => hashes[relativePath] = sha256;

    /// <summary>The hash recorded when the file was last read, or null if it was not read in this session.</summary>
    public string? HashOf(string relativePath) => hashes.TryGetValue(relativePath, out var hash) ? hash : null;
}
