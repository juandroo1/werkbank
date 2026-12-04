using System.Security.Cryptography;
using System.Text;

using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>The encodings the write tools keep: UTF-8 with or without byte order mark, UTF-16 with one.</summary>
public enum TextEncoding
{
    Utf8,
    Utf8Bom,
    Utf16LittleEndian,
    Utf16BigEndian,
}

/// <summary>
/// The content of a text file as the write tools see it: text, encoding and the SHA-256 of the bytes, so a change
/// keeps the encoding and the read tracker can tell whether the file changed since it was read.
/// </summary>
public sealed record FileContent(string Text, TextEncoding Encoding, string Sha256)
{
    public const long MaxSize = 10 * 1024 * 1024;

    /// <summary>Whether most line breaks of the text are CRLF.</summary>
    public bool UsesCrlf => CountCrlf(Text) * 2 > Text.Count(character => character == '\n');

    /// <summary>Reads the whole file; the caller checks <see cref="MaxSize"/> first.</summary>
    /// <param name="strict">Refuse invalid bytes instead of replacing them (they would be lost when writing back).</param>
    /// <exception cref="DecoderFallbackException">Strict and the bytes are not valid in the encoding.</exception>
    public static FileContent Read(GuardedFile file, bool strict)
    {
        ArgumentNullException.ThrowIfNull(file);

        using var buffer = new MemoryStream();
        file.Stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        var (encoding, preamble) = Detect(bytes);
        var text = Encoder(encoding, strict).GetString(bytes, preamble, bytes.Length - preamble);
        return new FileContent(text, encoding, Hash(bytes));
    }

    /// <summary>The text in the given encoding, with byte order mark where the encoding has one.</summary>
    public static byte[] Encode(string text, TextEncoding encoding)
    {
        var codec = Encoder(encoding, strict: true);
        return [.. codec.GetPreamble(), .. codec.GetBytes(text)];
    }

    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Line breaks as LF, or all as CRLF.</summary>
    public static string WithLineEndings(string text, bool crlf)
    {
        var lf = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        return crlf ? lf.Replace("\n", "\r\n", StringComparison.Ordinal) : lf;
    }

    private static int CountCrlf(string text)
    {
        var count = 0;
        for (var index = text.IndexOf("\r\n", StringComparison.Ordinal); index >= 0; index = text.IndexOf("\r\n", index + 2, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static (TextEncoding Encoding, int Preamble) Detect(byte[] bytes) => bytes switch
    {
        [0xEF, 0xBB, 0xBF, ..] => (TextEncoding.Utf8Bom, 3),
        [0xFF, 0xFE, ..] => (TextEncoding.Utf16LittleEndian, 2),
        [0xFE, 0xFF, ..] => (TextEncoding.Utf16BigEndian, 2),
        _ => (TextEncoding.Utf8, 0),
    };

    private static Encoding Encoder(TextEncoding encoding, bool strict) => encoding switch
    {
        TextEncoding.Utf8 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: strict),
        TextEncoding.Utf8Bom => new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: strict),
        TextEncoding.Utf16LittleEndian => new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: strict),
        TextEncoding.Utf16BigEndian => new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: strict),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
    };
}
