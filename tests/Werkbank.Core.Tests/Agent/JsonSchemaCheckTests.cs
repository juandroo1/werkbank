using System.Text.Json;

using Werkbank.Core.Agent;

namespace Werkbank.Core.Tests.Agent;

public class JsonSchemaCheckTests
{
    private const string TodoSchema = """
        {
          "type": "object",
          "properties": {
            "items": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "text": { "type": "string" },
                  "status": { "type": "string", "enum": ["pending", "in_progress", "done"] }
                },
                "required": ["text", "status"],
                "additionalProperties": false
              }
            },
            "start_line": { "type": "integer" },
            "ratio": { "type": "number" },
            "replace_all": { "type": "boolean" }
          },
          "required": ["items"],
          "additionalProperties": false
        }
        """;

    [Theory]
    [InlineData("""{"items":[]}""")]
    [InlineData("""{"items":[{"text":"a","status":"done"}],"start_line":3,"ratio":0.5,"replace_all":true}""")]
    [InlineData("""{"items":[],"ratio":2}""")]
    public void Accepts_valid_input(string input)
    {
        Assert.Null(Check(input));
    }

    [Theory]
    [InlineData("""[]""", "input must be an object")]
    [InlineData("""{"items":{}}""", "property \"items\" must be an array")]
    [InlineData("""{"items":[{"text":"a"}]}""", "missing required property \"items[0].status\"")]
    [InlineData("""{"items":[{"text":"a","status":"later"}]}""", "property \"items[0].status\" must be one of \"pending\", \"in_progress\", \"done\"")]
    [InlineData("""{"items":[{"text":"a","status":"done","x":1}]}""", "unknown property \"items[0].x\"")]
    [InlineData("""{"items":[],"start_line":1.5}""", "property \"start_line\" must be an integer")]
    [InlineData("""{"items":[],"start_line":"3"}""", "property \"start_line\" must be an integer")]
    [InlineData("""{"items":[],"replace_all":"yes"}""", "property \"replace_all\" must be a boolean")]
    [InlineData("""{"items":[],"ratio":"half"}""", "property \"ratio\" must be a number")]
    public void Names_the_first_problem(string input, string problem)
    {
        Assert.Equal(problem, Check(input));
    }

    [Fact]
    public void Open_objects_allow_extra_properties()
    {
        var schema = JsonDocument.Parse("""{"type":"object","properties":{"a":{"type":"string"}}}""").RootElement;

        Assert.Null(JsonSchemaCheck.FirstProblem(schema, JsonDocument.Parse("""{"a":"x","b":2}""").RootElement));
    }

    private static string? Check(string input) =>
        JsonSchemaCheck.FirstProblem(JsonDocument.Parse(TodoSchema).RootElement, JsonDocument.Parse(input).RootElement);
}
