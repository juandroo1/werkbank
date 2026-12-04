using System.Text.Json;

namespace Werkbank.Bench.Running;

/// <summary>Counts from a transcript that the run result does not carry (spec AK-9.3): tool errors and approvals.</summary>
public sealed record TranscriptCounts(int ToolErrors, int Approvals)
{
    /// <summary>Permission decisions that needed a person: asked interactively or denied headless.</summary>
    private static readonly string[] PersonSources = ["user", "headless"];

    public static TranscriptCounts Read(string jsonl)
    {
        ArgumentNullException.ThrowIfNull(jsonl);

        var (errors, approvals) = (0, 0);
        foreach (var line in jsonl.Split('\n'))
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                var type = root.TryGetProperty("type", out var value) ? value.GetString() : null;
                if (type == "tool_call" && root.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True)
                {
                    errors++;
                }
                else if (type == "permission" && root.TryGetProperty("source", out var source) && PersonSources.Contains(source.GetString()))
                {
                    approvals++;
                }
            }
            catch (JsonException)
            {
                // A line cut off by a crash does not change the counts of the others.
            }
        }

        return new TranscriptCounts(errors, approvals);
    }
}
