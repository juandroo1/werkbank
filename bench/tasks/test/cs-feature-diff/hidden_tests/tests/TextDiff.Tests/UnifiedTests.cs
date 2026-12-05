using System.Text.RegularExpressions;
using Xunit;

namespace TextDiff.Tests;

public partial class UnifiedTests
{
    private const string Marker = "\\ No newline at end of file";

    private static string Lines(params int[] numbers) => string.Concat(numbers.Select(n => $"line {n}\n"));

    [Theory]
    [InlineData("b\nc\n", "a\nb\nc\n", 3, "@@ -1,2 +1,3 @@\n+a\n b\n c\n")]
    [InlineData("a\nb\nc\nd\n", "a\nb\nc\n", 1, "@@ -3,2 +3 @@\n c\n-d\n")]
    [InlineData("", "x\ny\n", 3, "@@ -0,0 +1,2 @@\n+x\n+y\n")]
    [InlineData("x\n", "", 3, "@@ -1 +0,0 @@\n-x\n")]
    [InlineData("a\nb", "a\nb\n", 3, "@@ -1,2 +1,2 @@\n a\n-b\n\\ No newline at end of file\n+b\n")]
    [InlineData("a\nb\n", "a\nb", 3, "@@ -1,2 +1,2 @@\n a\n-b\n+b\n\\ No newline at end of file\n")]
    [InlineData("a\nb", "x\nb", 3, "@@ -1,2 +1,2 @@\n-a\n+x\n b\n\\ No newline at end of file\n")]
    [InlineData("a\nb\nc\n", "a\nB\nc\n", 0, "@@ -2 +2 @@\n-b\n+B\n")]
    [InlineData("a\nc\n", "a\nb\nc\n", 0, "@@ -1,0 +2 @@\n+b\n")]
    [InlineData("a\r\nb\r\n", "a\r\nc\r\n", 3, "@@ -1,2 +1,2 @@\n a\r\n-b\r\n+c\r\n")]
    public void Exact_hunks(string oldText, string newText, int context, string hunks)
    {
        Assert.Equal("--- a\n+++ b\n" + hunks, Differ.Unified(oldText, newText, context: context));
    }

    [Fact]
    public void Equal_texts()
    {
        Assert.Equal("", Differ.Unified("", ""));
        Assert.Equal("", Differ.Unified("a\nb", "a\nb"));
        Assert.NotEqual("", Differ.Unified("a", "a\n"));
    }

    [Fact]
    public void Names_and_invalid_context()
    {
        Assert.StartsWith("--- old.md\n+++ new.md\n@@ ", Differ.Unified("a\n", "b\n", "old.md", "new.md"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Differ.Unified("a\n", "b\n", context: -1));
    }

    [Fact]
    public void Changes_close_together_share_a_hunk()
    {
        var old = Lines(1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
        Assert.Equal(
            "--- a\n+++ b\n@@ -1,6 +1,6 @@\n line 1\n-line 2\n+line two\n line 3\n line 4\n-line 5\n+line five\n line 6\n",
            Differ.Unified(old, old.Replace("line 2\n", "line two\n").Replace("line 5\n", "line five\n"), context: 1));
        Assert.Equal(
            "--- a\n+++ b\n@@ -1,3 +1,3 @@\n line 1\n-line 2\n+line two\n line 3\n@@ -8,3 +8,3 @@\n line 8\n-line 9\n+line nine\n line 10\n",
            Differ.Unified(old, old.Replace("line 2\n", "line two\n").Replace("line 9\n", "line nine\n"), context: 1));
        Assert.Equal(
            "--- a\n+++ b\n@@ -1,10 +1,10 @@\n line 1\n-line 2\n+line two\n line 3\n line 4\n line 5\n line 6\n line 7\n line 8\n-line 9\n+line nine\n line 10\n",
            Differ.Unified(old, old.Replace("line 2\n", "line two\n").Replace("line 9\n", "line nine\n"), context: 3));
    }

    [Fact]
    public void Random_texts_give_minimal_and_correct_diffs()
    {
        var random = new Random(4711);
        for (var round = 0; round < 400; round++)
        {
            var oldText = RandomText(random);
            var newText = random.Next(4) == 0 ? Mutate(random, oldText) : RandomText(random);
            var context = random.Next(5);
            var diff = Differ.Unified(oldText, newText, context: context);
            if (oldText == newText)
            {
                Assert.Equal("", diff);
                continue;
            }

            Check(oldText, newText, context, diff);
        }
    }

    [Fact]
    public void Long_texts()
    {
        var old = string.Concat(Enumerable.Range(1, 3000).Select(n => $"{n % 7} {n}\n"));
        var changed = old.Replace("3 1000\n", "x\n").Replace("5 2500\n", "").Replace("1 15\n", "1 15\nnew\n");
        Check(old, changed, 3, Differ.Unified(old, changed));
    }

    private static string RandomText(Random random)
    {
        var count = random.Next(0, 14);
        var lines = Enumerable.Range(0, count).Select(_ => "abcd"[random.Next(4)].ToString());
        var text = string.Join("\n", lines);
        return count > 0 && random.Next(3) > 0 ? text + "\n" : text;
    }

    private static string Mutate(Random random, string text)
    {
        var lines = text.Split('\n').ToList();
        var index = random.Next(lines.Count);
        lines[index] = lines[index] + "x";
        return string.Join("\n", lines);
    }

    private readonly record struct Line(string Text, bool Newline);

    private static List<Line> Split(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var parts = text.Split('\n');
        var newline = parts[^1].Length == 0;
        var count = newline ? parts.Length - 1 : parts.Length;
        return [.. parts.Take(count).Select((part, i) => new Line(part, i < count - 1 || newline))];
    }

    private static int Lcs(List<Line> a, List<Line> b)
    {
        var table = new int[a.Count + 1, b.Count + 1];
        for (var i = 1; i <= a.Count; i++)
        {
            for (var j = 1; j <= b.Count; j++)
            {
                table[i, j] = a[i - 1] == b[j - 1] ? table[i - 1, j - 1] + 1 : Math.Max(table[i - 1, j], table[i, j - 1]);
            }
        }

        return table[a.Count, b.Count];
    }

    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@$")]
    private static partial Regex HunkHeader();

    /// <summary>Applies the diff to the old text and checks it against the rules of the task.</summary>
    private static void Check(string oldText, string newText, int context, string diff)
    {
        var a = Split(oldText);
        var b = Split(newText);
        Assert.EndsWith("\n", diff);
        var lines = diff[..^1].Split('\n');
        Assert.Equal("--- a", lines[0]);
        Assert.Equal("+++ b", lines[1]);

        var result = new List<Line>();
        var position = 0;
        var changes = 0;
        var previousTrailing = -1;
        var i = 2;
        Assert.True(i < lines.Length, "no hunks");
        while (i < lines.Length)
        {
            var header = HunkHeader().Match(lines[i]);
            Assert.True(header.Success, $"bad hunk header {lines[i]}");
            var oldCount = header.Groups[2].Success ? int.Parse(header.Groups[2].Value) : 1;
            var oldStart = int.Parse(header.Groups[1].Value);
            var newCount = header.Groups[4].Success ? int.Parse(header.Groups[4].Value) : 1;
            var newStart = int.Parse(header.Groups[3].Value);
            Assert.False(header.Groups[2].Success && oldCount == 1, lines[i]);
            Assert.False(header.Groups[4].Success && newCount == 1, lines[i]);
            var firstOld = oldCount == 0 ? oldStart : oldStart - 1;
            Assert.True(firstOld >= position, "hunks overlap or are out of order");
            var gap = firstOld - position;
            result.AddRange(a.GetRange(position, firstOld - position));
            Assert.Equal(newCount == 0 ? result.Count : result.Count + 1, newStart);
            position = firstOld;
            i++;

            var body = new List<(char Kind, int Old, int New)>();
            while (i < lines.Length && !lines[i].StartsWith("@@", StringComparison.Ordinal))
            {
                var kind = lines[i][0];
                var text = lines[i][1..];
                var marker = i + 1 < lines.Length && lines[i + 1] == Marker;
                switch (kind)
                {
                    case ' ':
                        Assert.Equal(a[position], new Line(text, !marker));
                        result.Add(a[position]);
                        body.Add((' ', position++, result.Count - 1));
                        break;
                    case '-':
                        Assert.Equal(a[position], new Line(text, !marker));
                        body.Add(('-', position++, result.Count));
                        changes++;
                        break;
                    case '+':
                        result.Add(new Line(text, !marker));
                        body.Add(('+', position, result.Count - 1));
                        changes++;
                        break;
                    default:
                        Assert.Fail($"unexpected line {lines[i]}");
                        break;
                }

                i += marker ? 2 : 1;
            }

            Assert.Equal(oldCount, body.Count(line => line.Kind != '+'));
            Assert.Equal(newCount, body.Count(line => line.Kind != '-'));
            var changed = body.Select((line, index) => (line.Kind, index)).Where(line => line.Kind != ' ').Select(line => line.index).ToList();
            Assert.NotEmpty(changed);
            var leading = changed[0];
            var trailing = body.Count - 1 - changed[^1];
            Assert.True(leading == context || (leading < context && body[0].Old == 0), "leading context");
            Assert.True(trailing == context || (trailing < context && position == a.Count), "trailing context");
            for (var k = 1; k < changed.Count; k++)
            {
                Assert.True(changed[k] - changed[k - 1] - 1 <= 2 * context, "gap inside a hunk is too large");
                if (body[changed[k - 1]].Kind == '+' && body[changed[k]].Kind == '-')
                {
                    Assert.True(changed[k] - changed[k - 1] > 1, "removed lines must come before added lines");
                }
            }

            if (previousTrailing >= 0)
            {
                Assert.True(previousTrailing + gap + leading > 2 * context, "hunks closer than 2 x context");
            }

            previousTrailing = trailing;
        }

        result.AddRange(a.GetRange(position, a.Count - position));
        Assert.Equal(b, result);
        Assert.Equal(a.Count + b.Count - 2 * Lcs(a, b), changes);
    }
}
