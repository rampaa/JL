using System.Text.Json.Serialization;

namespace JL.Core.External.LLM;

public sealed record LLMMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content)
{
    public string? Thinking { get; init; }
    public LLMUsage? Usage { get; init; }
    public bool Truncated { get; init; }
}
