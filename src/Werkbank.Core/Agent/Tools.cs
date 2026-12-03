using System.Text.Json;

using Werkbank.Core.Llm;

namespace Werkbank.Core.Agent;

/// <summary>Result of one tool call, as it goes back to the model.</summary>
public sealed record ToolOutcome(string Content, bool IsError = false)
{
    public static ToolOutcome Success(string content) => new(content);

    public static ToolOutcome Error(string content) => new(content, IsError: true);
}

/// <summary>A tool the model can call. Implementations follow in phase 2; the input is already checked against the schema.</summary>
public interface ITool
{
    ToolDefinition Definition { get; }

    Task<ToolOutcome> ExecuteAsync(JsonElement input, CancellationToken cancellationToken);
}

/// <summary>Decision about one tool call before it runs.</summary>
public sealed record GateDecision(bool Allowed, string? Reason = null)
{
    public static GateDecision Allow { get; } = new(true);

    public static GateDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// Checked before every tool call (plan.md, section 3). The permission system with modes, rules and approvals
/// implements it in task 2.5.
/// </summary>
public interface IToolCallGate
{
    Task<GateDecision> CheckAsync(ToolUseBlock call, CancellationToken cancellationToken);
}

/// <summary>Lets every call through; until the permission system exists (task 2.5) and in tests.</summary>
public sealed class AllowAllGate : IToolCallGate
{
    public static AllowAllGate Instance { get; } = new();

    public Task<GateDecision> CheckAsync(ToolUseBlock call, CancellationToken cancellationToken) => Task.FromResult(GateDecision.Allow);
}

/// <summary>
/// Runs tool calls: input valid, tool known, schema met, gate allows, then the tool. Every failure becomes a tool error
/// for the model, never an exception for the loop. The tool list is fixed for the whole session.
/// </summary>
public sealed class ToolDispatcher
{
    private readonly Dictionary<string, ITool> tools;
    private readonly IToolCallGate gate;

    public ToolDispatcher(IEnumerable<ITool> tools, IToolCallGate gate)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(gate);

        this.tools = new Dictionary<string, ITool>(StringComparer.Ordinal);
        foreach (var tool in tools)
        {
            if (!this.tools.TryAdd(tool.Definition.Name, tool))
            {
                throw new ArgumentException($"Tool «{tool.Definition.Name}» ist doppelt registriert.", nameof(tools));
            }
        }

        this.gate = gate;
        Definitions = [.. this.tools.Values.Select(tool => tool.Definition)];
    }

    public IReadOnlyList<ToolDefinition> Definitions { get; }

    /// <exception cref="OperationCanceledException">Cancelled; the caller reports the call as cancelled.</exception>
    public async Task<ToolOutcome> ExecuteAsync(ToolUseBlock call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (!call.HasValidInput)
        {
            return ToolOutcome.Error(call.InputError!);
        }

        if (!tools.TryGetValue(call.Name, out var tool))
        {
            return ToolOutcome.Error($"Unknown tool \"{call.Name}\". Available tools: {string.Join(", ", tools.Keys)}.");
        }

        var problem = JsonSchemaCheck.FirstProblem(tool.Definition.InputSchema, call.Input);
        if (problem is not null)
        {
            return ToolOutcome.Error($"Invalid input for {call.Name}: {problem}");
        }

        var decision = await gate.CheckAsync(call, cancellationToken);
        if (!decision.Allowed)
        {
            return ToolOutcome.Error($"Denied: {decision.Reason}");
        }

        try
        {
            return await tool.ExecuteAsync(call.Input, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return ToolOutcome.Error($"Tool {call.Name} failed: {exception.Message}");
        }
    }
}

/// <summary>
/// Checks tool input against the subset of JSON Schema Werkbank's tools use: <c>type</c>, <c>properties</c>,
/// <c>required</c>, <c>additionalProperties: false</c>, <c>enum</c> and <c>items</c>. Needed because
/// <c>eager_input_streaming</c> turns off the API's own check.
/// </summary>
public static class JsonSchemaCheck
{
    /// <summary>First violation as text for the model, or null if the value fits the schema.</summary>
    public static string? FirstProblem(JsonElement schema, JsonElement value) => Check(schema, value, "");

    /// <param name="path">Location of the value, e.g. <c>items[0].status</c>; empty for the whole input.</param>
    private static string? Check(JsonElement schema, JsonElement value, string path)
    {
        if (schema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && !HasType(value, type.GetString()!))
        {
            return $"{Name(path)} must be {Article(type.GetString()!)}";
        }

        if (schema.TryGetProperty("enum", out var allowed) && allowed.ValueKind == JsonValueKind.Array
            && !allowed.EnumerateArray().Any(option => JsonElement.DeepEquals(option, value)))
        {
            return $"{Name(path)} must be one of {string.Join(", ", allowed.EnumerateArray().Select(option => option.GetRawText()))}";
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            return CheckObject(schema, value, path);
        }

        if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                if (Check(items, item, $"{path}[{index++}]") is { } problem)
                {
                    return problem;
                }
            }
        }

        return null;
    }

    private static string? CheckObject(JsonElement schema, JsonElement value, string path)
    {
        var properties = schema.TryGetProperty("properties", out var declared) ? declared : default;
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(item => item.GetString()!))
            {
                if (!value.TryGetProperty(name, out _))
                {
                    return $"missing required property \"{Child(path, name)}\"";
                }
            }
        }

        var closed = schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False;
        foreach (var property in value.EnumerateObject())
        {
            if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(property.Name, out var propertySchema))
            {
                if (Check(propertySchema, property.Value, Child(path, property.Name)) is { } problem)
                {
                    return problem;
                }
            }
            else if (closed)
            {
                return $"unknown property \"{Child(path, property.Name)}\"";
            }
        }

        return null;
    }

    private static string Child(string path, string name) => path.Length == 0 ? name : $"{path}.{name}";

    private static string Name(string path) => path.Length == 0 ? "input" : $"property \"{path}\"";

    private static bool HasType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => true,
    };

    private static string Article(string type) => type is "object" or "array" or "integer" ? $"an {type}" : $"a {type}";
}
