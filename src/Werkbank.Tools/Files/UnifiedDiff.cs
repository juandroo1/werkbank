using System.Globalization;
using System.Text;

using DiffPlex;
using DiffPlex.Chunkers;

namespace Werkbank.Tools.Files;

/// <summary>A unified diff of two texts, line by line with three lines of context, as <c>git diff</c> shows it.</summary>
public static class UnifiedDiff
{
    private const int Context = 3;

    /// <summary>Marks a last line without a line break, so a change of only the final line break is a difference.</summary>
    private const char NoNewline = '\0';

    /// <param name="path">Path relative to the workspace, for the headers.</param>
    /// <param name="before">The old text; null for a new file.</param>
    /// <param name="after">The new text.</param>
    /// <returns>The diff; empty if nothing changed.</returns>
    public static string Create(string path, string? before, string after)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(after);

        var oldText = Normalize(before ?? "");
        var newText = Normalize(after);
        var result = new Differ().CreateDiffs(oldText, newText, ignoreWhiteSpace: false, ignoreCase: false, new CustomFunctionChunker(Lines));
        if (result.DiffBlocks.Count == 0)
        {
            return "";
        }

        var a = result.PiecesOld;
        var b = result.PiecesNew;
        var output = new StringBuilder();
        output.Append(before is null ? "--- /dev/null\n" : $"--- a/{path}\n").Append(CultureInfo.InvariantCulture, $"+++ b/{path}\n");

        var blocks = result.DiffBlocks;
        var first = 0;
        while (first < blocks.Count)
        {
            // Blocks whose gap fits into the context of both sides go into one hunk.
            var last = first;
            while (last + 1 < blocks.Count && blocks[last + 1].DeleteStartA - (blocks[last].DeleteStartA + blocks[last].DeleteCountA) <= 2 * Context)
            {
                last++;
            }

            var aFrom = Math.Max(0, blocks[first].DeleteStartA - Context);
            var bFrom = blocks[first].InsertStartB - (blocks[first].DeleteStartA - aFrom);
            var aEnd = blocks[last].DeleteStartA + blocks[last].DeleteCountA;
            var aTo = Math.Min(a.Count, aEnd + Context);
            var bTo = blocks[last].InsertStartB + blocks[last].InsertCountB + (aTo - aEnd);
            output.Append(CultureInfo.InvariantCulture, $"@@ -{Range(aFrom, aTo - aFrom)} +{Range(bFrom, bTo - bFrom)} @@\n");

            var cursor = aFrom;
            for (var index = first; index <= last; index++)
            {
                var block = blocks[index];
                for (; cursor < block.DeleteStartA; cursor++)
                {
                    Line(output, ' ', a[cursor]);
                }

                for (var line = 0; line < block.DeleteCountA; line++)
                {
                    Line(output, '-', a[block.DeleteStartA + line]);
                }

                for (var line = 0; line < block.InsertCountB; line++)
                {
                    Line(output, '+', b[block.InsertStartB + line]);
                }

                cursor = block.DeleteStartA + block.DeleteCountA;
            }

            for (; cursor < aTo; cursor++)
            {
                Line(output, ' ', a[cursor]);
            }

            first = last + 1;
        }

        return output.ToString();
    }

    /// <summary>The text with LF only, so CRLF files show without carriage returns.</summary>
    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string[] Lines(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var lines = text.Split('\n');
        if (lines[^1].Length == 0)
        {
            return lines[..^1];
        }

        lines[^1] += NoNewline;
        return lines;
    }

    private static string Range(int from, int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{(count == 0 ? from : from + 1)},{count}");

    private static void Line(StringBuilder output, char marker, string line)
    {
        output.Append(marker);
        if (line.Length > 0 && line[^1] == NoNewline)
        {
            output.Append(line.AsSpan(0, line.Length - 1)).Append("\n\\ No newline at end of file\n");
        }
        else
        {
            output.Append(line).Append('\n');
        }
    }
}
