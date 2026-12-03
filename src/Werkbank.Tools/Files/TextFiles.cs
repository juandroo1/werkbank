namespace Werkbank.Tools.Files;

internal static class TextFiles
{
    private const int Probe = 8192;

    /// <summary>
    /// A file is binary if its first 8 KB contain a NUL byte, as Git and ripgrep decide; UTF-16 with a byte order
    /// mark counts as text. The stream is back at the start afterwards.
    /// </summary>
    public static bool IsBinary(Stream stream)
    {
        var buffer = new byte[Probe];
        var length = stream.ReadAtLeast(buffer, Probe, throwOnEndOfStream: false);
        stream.Position = 0;
        if (length >= 2 && ((buffer[0] == 0xFF && buffer[1] == 0xFE) || (buffer[0] == 0xFE && buffer[1] == 0xFF)))
        {
            return false;
        }

        return Array.IndexOf(buffer, (byte)0, 0, length) >= 0;
    }

    /// <summary>The line, cut to <paramref name="limit"/> characters with a note how long it was.</summary>
    public static string Cut(string line, int limit) =>
        line.Length <= limit ? line : $"{line[..limit]} [... line cut at {limit} of {line.Length} characters]";
}
