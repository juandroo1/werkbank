using System.Globalization;
using System.Text.Json;

using Werkbank.Core.Agent;
using Werkbank.Core.Llm;
using Werkbank.Tools.Files;

namespace Werkbank.Tools.Todo;

/// <summary><c>todo_write</c> (spec AK-6.1, plan.md, section 4): replaces the task list of the session.</summary>
public sealed class TodoWriteTool(TodoList list) : ITool
{
    public const string Name = "todo_write";
    public const int MaxItems = 100;
    public const int MaxTextLength = 500;

    public ToolDefinition Definition { get; } = new(
        Name,
        ToolPrompts.Description(Name),
        ToolPrompts.Schema("""
            {
              "type": "object",
              "properties": {
                "items": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "text": { "type": "string" },
                      "status": { "type": "string", "enum": ["pending", "in_progress", "completed"] }
                    },
                    "required": ["text", "status"],
                    "additionalProperties": false
                  }
                }
              },
              "required": ["items"],
              "additionalProperties": false
            }
            """));

    public Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        if (Parse(input, out var error) is not { } items)
        {
            return Task.FromResult(ToolOutcome.Error(error!));
        }

        list.Replace(items);
        if (items.Count == 0)
        {
            return Task.FromResult(ToolOutcome.Success("Todo list cleared."));
        }

        int Count(TodoStatus status) => items.Count(item => item.Status == status);
        return Task.FromResult(ToolOutcome.Success(string.Create(
            CultureInfo.InvariantCulture,
            $"Todo list updated: {items.Count} {(items.Count == 1 ? "item" : "items")} ({Count(TodoStatus.Completed)} completed, {Count(TodoStatus.InProgress)} in progress, {Count(TodoStatus.Pending)} pending).")));
    }

    /// <summary>The items of a call, or null with the error for the model. Text is trimmed.</summary>
    internal static IReadOnlyList<TodoItem>? Parse(JsonElement input, out string? error)
    {
        error = null;
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("items", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            error = "Invalid input for todo_write: missing \"items\".";
            return null;
        }

        var count = array.GetArrayLength();
        if (count > MaxItems)
        {
            error = $"Too many items: {count}; at most {MaxItems} are allowed.";
            return null;
        }

        var items = new List<TodoItem>(count);
        var number = 0;
        foreach (var entry in array.EnumerateArray())
        {
            number++;
            var text = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("text", out var textValue) && textValue.ValueKind == JsonValueKind.String
                ? textValue.GetString()!.Trim()
                : "";
            if (text.Length == 0)
            {
                error = $"Item {number} has no text.";
                return null;
            }

            if (text.Length > MaxTextLength)
            {
                error = $"Item {number} is longer than {MaxTextLength} characters.";
                return null;
            }

            var status = entry.TryGetProperty("status", out var statusValue) && statusValue.ValueKind == JsonValueKind.String
                ? statusValue.GetString() switch
                {
                    "pending" => TodoStatus.Pending,
                    "in_progress" => TodoStatus.InProgress,
                    "completed" => TodoStatus.Completed,
                    _ => (TodoStatus?)null,
                }
                : null;
            if (status is null)
            {
                error = $"Item {number} needs a status: \"pending\", \"in_progress\" or \"completed\".";
                return null;
            }

            items.Add(new TodoItem(text, status.Value));
        }

        return items;
    }
}
