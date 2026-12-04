using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Paths;

namespace Werkbank.Tools.Files;

/// <summary>
/// <c>read_file</c> (spec AK-2.1): a text file with line numbers, optionally a line range, cut to 2000 lines and
/// 100000 characters. The file is read line by line to the end, for the line count and the hash in the read tracker.
/// </summary>
public sealed class ReadFileTool(PathGuard guard, ReadTracker tracker) : ITool
{
    public const int MaxLines = 2000;
    public const int MaxCharacters = 100_000;
    public const int MaxLineLength = 2000;

    public ToolDefinition Definition { get; } = new(
        "read_file",
        ToolPrompts.Description("read_file"),
        ToolPrompts.Schema("""
            {
              "type": "object",
              "properties": {
                "path": { "type": "string" },
                "start_line": { "type": "integer" },
                "end_line": { "type": "integer" }
              },
              "required": ["path"],
              "additionalProperties": false
            }
            """));

    public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var path = input.GetProperty("path").GetString()!;
        var start = input.TryGetProperty("start_line", out var startValue) ? startValue.GetInt64() : 1;
        long? end = input.TryGetProperty("end_line", out var endValue) ? endValue.GetInt64() : null;
        if (start < 1)
        {
            return Task.FromResult(ToolOutcome.Error("start_line must be at least 1."));
        }

        if (end < start)
        {
            return Task.FromResult(ToolOutcome.Error("end_line must not be smaller than start_line."));
        }

        try
        {
            using var file = guard.OpenRead(path);
            return Task.FromResult(Read(path, file, start, end, cancellationToken));
        }
        catch (PathGuardException exception)
        {
            return Task.FromResult(ToolOutcome.Error(exception.Message));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult(ToolOutcome.Error($"File not found: \"{path}\"."));
        }
    }

    private ToolOutcome Read(string path, GuardedFile file, long start, long? end, CancellationToken cancellationToken)
    {
        var stream = file.Stream;
        if (TextFiles.IsBinary(stream))
        {
            return ToolOutcome.Error($"\"{path}\" is a binary file ({stream.Length} bytes); read_file only shows text files.");
        }

        using var hash = SHA256.Create();
        using var hashing = new CryptoStream(stream, hash, CryptoStreamMode.Read, leaveOpen: true);
        using var reader = new StreamReader(hashing, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        var lastWanted = Math.Min(end ?? long.MaxValue, start + MaxLines - 1);
        var shown = new List<(long Number, string Text)>();
        var characters = 0;
        var stoppedForCharacters = false;
        long total = 0;
        while (reader.ReadLine() is { } line)
        {
            total++;
            if (total % 10_000 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (total < start || total > lastWanted || stoppedForCharacters)
            {
                continue;
            }

            var text = TextFiles.Cut(line, MaxLineLength);
            if (characters + text.Length > MaxCharacters && shown.Count > 0)
            {
                stoppedForCharacters = true;
                continue;
            }

            characters += text.Length;
            shown.Add((total, text));
        }

        // Read to the end so the hash covers the whole file.
        hashing.CopyTo(Stream.Null);
        tracker.Record(file.Path.RelativePath, Convert.ToHexStringLower(hash.Hash!));

        if (total == 0)
        {
            return ToolOutcome.Success("(empty file)");
        }

        if (start > total)
        {
            return ToolOutcome.Error($"start_line {start} is beyond the end of the file ({total} lines).");
        }

        var width = shown[^1].Number.ToString(CultureInfo.InvariantCulture).Length;
        var output = new StringBuilder();
        foreach (var (number, text) in shown)
        {
            output.Append(number.ToString(CultureInfo.InvariantCulture).PadLeft(width)).Append('\t').Append(text).Append('\n');
        }

        var last = shown[^1].Number;
        if (stoppedForCharacters)
        {
            output.Append(CultureInfo.InvariantCulture, $"[Stopped after {characters} characters at line {last} of {total}. Use start_line to continue.]");
        }
        else if (start > 1 || last < total)
        {
            output.Append(CultureInfo.InvariantCulture, $"[Lines {start}-{last} of {total} shown. Use start_line and end_line to read more.]");
        }

        return ToolOutcome.Success(output.ToString().TrimEnd('\n'));
    }
}
