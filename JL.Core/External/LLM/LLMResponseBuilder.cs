using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace JL.Core.External.LLM;

internal sealed class LLMResponseBuilder
{
    private static readonly JsonSerializerOptions s_options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private readonly StringBuilder _text = new();
    private readonly StringBuilder _thinking = new();
    private TimeSpan _nextUpdate;
    private string? _finishReason;
    private Usage? _usage;
    private Timings? _timings;
    private int? _contextLength;

    public bool HasFinishReason => _finishReason is not null;

    public void Append(string data, IProgress<LLMMessage>? progress = null)
    {
        Chunk chunk = JsonSerializer.Deserialize<Chunk>(data, s_options) ?? throw new JsonException();
        if (chunk.Error is JsonElement error)
        {
            CheckError(error.ToString());
            throw new LLMException("The server reported an error while generating the reply. Retry or check your model settings.");
        }

        // Usage may arrive on its own after finish_reason, with an empty choices array.
        _usage = chunk.Usage ?? _usage;
        _timings = chunk.Timings ?? _timings;
        _contextLength = chunk.ContextLength ?? chunk.NCtx ?? _usage?.ContextLength ?? _contextLength;
        if (chunk.Choices is not [{ } choice, ..])
        {
            return;
        }

        _finishReason = choice.FinishReason ?? _finishReason;
        if ((choice.Delta ?? choice.Message) is not Part part)
        {
            return;
        }

        _ = _thinking.Append(part.ReasoningContent ?? part.Reasoning ?? part.Thinking);
        _ = _text.Append(part.Content);
        if (progress is not null && _elapsed.Elapsed >= _nextUpdate && (_text.Length > 0 || _thinking.Length > 0))
        {
            // Avoid queuing a WPF layout pass for every token on fast servers.
            _nextUpdate = _elapsed.Elapsed + TimeSpan.FromMilliseconds(50);
            progress.Report(Snapshot(false));
        }
    }

    public LLMMessage Finish()
    {
        LLMMessage reply = Snapshot(true);
        return !string.IsNullOrWhiteSpace(reply.Content) ? reply
            : reply.Truncated
                ? throw new LLMException("The model reached its token limit before answering. Lower the thinking level or start a new chat.")
                : throw new JsonException("The server returned no assistant message.");
    }

    private LLMMessage Snapshot(bool final)
    {
        string text = _text.ToString();
        string thinking = _thinking.ToString();
        // Some templates put a leading <think> block directly in the answer.
        // A tag can span multiple deltas. Never flash a partial tag or reasoning in the answer.
        const string open = "<think>";
        const string close = "</think>";
        ReadOnlySpan<char> trimmed = text.AsSpan().TrimStart();
        if (trimmed.StartsWith(open, StringComparison.OrdinalIgnoreCase))
        {
            ReadOnlySpan<char> rest = trimmed[open.Length..];
            int end = rest.IndexOf(close, StringComparison.OrdinalIgnoreCase);
            if (end >= 0)
            {
                text = rest[(end + close.Length)..].TrimStart().ToString();
                rest = rest[..end];
            }
            else
            {
                text = "";
                int start = rest.LastIndexOf('<');
                if (start >= 0 && close.AsSpan().StartsWith(rest[start..], StringComparison.OrdinalIgnoreCase))
                {
                    rest = rest[..start];
                }
            }

            thinking = string.Concat(thinking, rest);
        }
        else if (!final && open.AsSpan().StartsWith(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            text = "";
        }

        return new LLMMessage("assistant", text)
        {
            Thinking = string.IsNullOrWhiteSpace(thinking) ? null : thinking.Trim(),
            Truncated = _finishReason is "length" or "max_tokens",
            Usage = CalculateUsage()
        };
    }

    private LLMUsage? CalculateUsage()
    {
        int? prompt = _usage?.PromptTokens ?? (_timings?.PromptN + (_timings?.CacheN ?? 0));
        int? completion = _usage?.CompletionTokens ?? _timings?.PredictedN;
        int? total = _usage?.TotalTokens ?? (prompt + completion);
        double? speed = _timings?.PredictedPerSecond;
        bool average = speed is not > 0;
        if (average)
        {
            speed = completion > 0 && _elapsed.Elapsed.TotalSeconds > 0 ? completion / _elapsed.Elapsed.TotalSeconds : null;
        }

        return total is null && prompt is null && completion is null && speed is null
            ? null
            : new LLMUsage(prompt, completion, total, _contextLength, speed, average);
    }

    public static void CheckError(string error)
    {
        if (error.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase)
            || error.Contains("context_window_exceeded", StringComparison.OrdinalIgnoreCase)
            || error.Contains("exceed_context_size", StringComparison.OrdinalIgnoreCase)
            || error.Contains("maximum context length", StringComparison.OrdinalIgnoreCase)
            || error.Contains("exceeds the context", StringComparison.OrdinalIgnoreCase)
            || error.Contains("exceeds the available context", StringComparison.OrdinalIgnoreCase)
            || error.Contains("prompt is too long", StringComparison.OrdinalIgnoreCase))
        {
            string counts = ContextCounts(error);
            throw new LLMException($"This chat exceeds the model’s context window{counts}. Start a new chat or increase the server’s context size and retry.");
        }

        if (error.Contains("reasoning_effort", StringComparison.OrdinalIgnoreCase))
        {
            throw new LLMException("The server rejected this thinking level. Choose Default or a level supported by the model and retry.");
        }
    }

    private static string ContextCounts(string error)
    {
        try
        {
            ContextError? details = JsonSerializer.Deserialize<ContextError>(error, s_options);
            return (details?.Error ?? details) is { NPromptTokens: > 0, NCtx: > 0 } limit
                ? $" ({limit.NPromptTokens:N0} input tokens, {limit.NCtx:N0} available)" : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    private sealed record ContextError(int? NPromptTokens, int? NCtx, ContextError? Error);
    private sealed record Chunk(Choice[]? Choices, Usage? Usage, Timings? Timings, int? ContextLength, int? NCtx, JsonElement? Error);
    private sealed record Choice(Part? Delta, Part? Message, string? FinishReason);
    private sealed record Part(string? Content, string? ReasoningContent, string? Reasoning, string? Thinking);
    private sealed record Usage(int? PromptTokens, int? CompletionTokens, int? TotalTokens, int? ContextLength);
    private sealed record Timings(int? PromptN, int? CacheN, int? PredictedN, double? PredictedPerSecond);
}
