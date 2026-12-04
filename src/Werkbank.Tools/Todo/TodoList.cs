using System.Text;
using System.Text.Json;

using Werkbank.Core.Llm;

namespace Werkbank.Tools.Todo;

public enum TodoStatus
{
    Pending,
    InProgress,
    Completed,
}

public sealed record TodoItem(string Text, TodoStatus Status);

/// <summary>
/// The task list of a session (spec AK-6.1). Only <c>todo_write</c> changes it; the terminal UI shows it through
/// <see cref="Changed"/> and <c>/todo</c>, the compaction (task 3.1) takes the open items from <see cref="Format"/>.
/// </summary>
public sealed class TodoList
{
    private readonly Lock gate = new();
    private IReadOnlyList<TodoItem> items = [];

    /// <summary>Raised after every successful <c>todo_write</c> with the new list.</summary>
    public event Action<IReadOnlyList<TodoItem>>? Changed;

    public IReadOnlyList<TodoItem> Items
    {
        get
        {
            lock (gate)
            {
                return items;
            }
        }
    }

    /// <summary>Replaces the whole list.</summary>
    public void Replace(IReadOnlyList<TodoItem> newItems)
    {
        ArgumentNullException.ThrowIfNull(newItems);

        IReadOnlyList<TodoItem> copy = [.. newItems];
        lock (gate)
        {
            items = copy;
        }

        Changed?.Invoke(copy);
    }

    /// <summary>One line per item: <c>[x]</c> completed, <c>[&gt;]</c> in progress, <c>[ ]</c> pending; empty for no items.</summary>
    public string Format()
    {
        var output = new StringBuilder();
        foreach (var item in Items)
        {
            var mark = item.Status switch
            {
                TodoStatus.Completed => "[x]",
                TodoStatus.InProgress => "[>]",
                _ => "[ ]",
            };
            output.Append(mark).Append(' ').Append(item.Text).Append('\n');
        }

        return output.ToString().TrimEnd('\n');
    }

    /// <summary>
    /// The list as the history leaves it, for <c>werkbank resume</c>: the last <c>todo_write</c> call whose result was
    /// not an error. Nothing new is stored in the transcript.
    /// </summary>
    public static TodoList FromHistory(IEnumerable<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var calls = new Dictionary<string, ToolUseBlock>(StringComparer.Ordinal);
        IReadOnlyList<TodoItem>? last = null;
        foreach (var block in messages.SelectMany(message => message.Content))
        {
            switch (block)
            {
                case ToolUseBlock { Name: TodoWriteTool.Name } call:
                    calls[call.Id] = call;
                    break;
                case ToolResultBlock { IsError: false } result when calls.TryGetValue(result.ToolUseId, out var call):
                    last = TodoWriteTool.Parse(call.Input, out _) ?? last;
                    break;
            }
        }

        var list = new TodoList();
        if (last is not null)
        {
            list.items = last;
        }

        return list;
    }
}
