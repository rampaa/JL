namespace JL.Core.External.LLM;

public sealed record LLMUsage(int? PromptTokens = null, int? CompletionTokens = null, int? TotalTokens = null,
    int? ContextLength = null, double? TokensPerSecond = null, bool IsRequestAverage = false);
