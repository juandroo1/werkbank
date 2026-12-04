using System.Globalization;
using System.Text;

namespace Werkbank.Sandbox;

/// <summary>
/// Keeps the beginning and the end of a command's output while it is read, so a flood of output never fills the
/// memory (spec AK-3.2): the first <c>head</c> characters, then a ring buffer for the last <c>tail</c> characters.
/// </summary>
public sealed class OutputBuffer(int head = OutputBuffer.DefaultHead, int tail = OutputBuffer.DefaultTail)
{
    public const int DefaultHead = 15_000;
    public const int DefaultTail = 15_000;

    private readonly StringBuilder start = new();
    private readonly char[] ring = new char[tail];
    private int ringStart;
    private int ringLength;

    /// <summary>All characters appended so far.</summary>
    public long Total { get; private set; }

    public void Append(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        Total += text.Length;
        var index = 0;
        if (start.Length < head)
        {
            var take = Math.Min(head - start.Length, text.Length);
            start.Append(text, 0, take);
            index = take;
        }

        for (; index < text.Length && ring.Length > 0; index++)
        {
            if (ringLength < ring.Length)
            {
                ring[(ringStart + ringLength++) % ring.Length] = text[index];
            }
            else
            {
                ring[ringStart] = text[index];
                ringStart = (ringStart + 1) % ring.Length;
            }
        }
    }

    /// <summary>Beginning and end; between them a note how much was cut, if anything was.</summary>
    public override string ToString()
    {
        var output = new StringBuilder(start.ToString());
        var cut = Total - start.Length - ringLength;
        if (cut > 0)
        {
            output.Append(CultureInfo.InvariantCulture, $"\n[... {cut} characters cut ...]\n");
        }

        for (var index = 0; index < ringLength; index++)
        {
            output.Append(ring[(ringStart + index) % ring.Length]);
        }

        return output.ToString();
    }
}
