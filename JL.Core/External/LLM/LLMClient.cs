using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Text.Json.Serialization;
using JL.Core.Utilities;

namespace JL.Core.External.LLM;

public static class LLMClient
{
    public const string DefaultUrl = "http://127.0.0.1:9931/v1/chat/completions";
    public const string DefaultModel = "local";
    public const LLMThinkingLevel DefaultThinkingLevel = LLMThinkingLevel.Low;

    private static readonly HttpClient s_client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        CheckCertificateRevocationList = true,
        UseCookies = false
    })
    {
        Timeout = TimeSpan.FromMinutes(5)
    };

    public static bool TryGetEndpoint(string address, [NotNullWhen(true)] out Uri? endpoint)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out endpoint)
            || endpoint.Scheme is not ("http" or "https") || endpoint.UserInfo.Length > 0 || endpoint.Fragment.Length > 0)
        {
            return false;
        }

        string path = endpoint.AbsolutePath.TrimEnd('/');
        if (path.Length is 0 || path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            endpoint = new UriBuilder(endpoint)
            {
                Path = path.Length is 0 ? "/v1/chat/completions" : $"{path}/chat/completions"
            }.Uri;
        }

        return true;
    }

    public static async Task<LLMMessage> CompleteChat(Uri endpoint, string model, string apiKey, LLMChat chat,
        IProgress<LLMMessage> progress, CancellationToken cancellationToken)
    {
        LLMMessage answer = await CompleteChat(s_client, endpoint, model, apiKey, chat, progress, cancellationToken).ConfigureAwait(false);
        return answer.Usage is { TotalTokens: not null, ContextLength: null } usage
            && await TryGetContextLength(s_client, endpoint, model, apiKey, cancellationToken).ConfigureAwait(false) is int length
            ? answer with { Usage = usage with { ContextLength = length } }
            : answer;
    }

    internal static async Task<int?> TryGetContextLength(HttpClient client, Uri endpoint, string model, string apiKey, CancellationToken cancellationToken)
    {
        // llama.cpp exposes the active slot size on /v1/models. The trained maximum can be much larger.
        if (!endpoint.IsLoopback || endpoint.AbsolutePath.TrimEnd('/') != "/v1/chat/completions" || endpoint.Query.Length > 0)
        {
            return null;
        }

        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(endpoint, "/v1/models"));
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode
                && await response.Content.ReadFromJsonAsync<Models>(timeout.Token).ConfigureAwait(false) is { Data: { } models })
            {
                Model? selected = models.Length is 1 && model == DefaultModel ? models[0] : models.FirstOrDefault(m => m?.Id == model);
                int? length = selected?.ContextLength ?? selected?.Meta?.NCtx;
                return length > 0 ? length : null;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            // Missing optional metadata must not turn a successful completion into an error.
            cancellationToken.ThrowIfCancellationRequested();
        }

        return null;
    }

    private sealed record Models(Model[]? Data);
    private sealed record Model(string? Id, [property: JsonPropertyName("context_length")] int? ContextLength, Metadata? Meta);
    private sealed record Metadata([property: JsonPropertyName("n_ctx")] int? NCtx);

    internal static async Task<LLMMessage> CompleteChat(HttpClient client, Uri endpoint, string model, string apiKey, LLMChat chat,
        IProgress<LLMMessage>? progress, CancellationToken cancellationToken)
    {
        // Keep saved thinking, timing and other local metadata out of follow-up prompts.
        var body = new
        {
            model,
            messages = chat.Messages.Select(static m => new { role = m.Role, content = m.Content }).ToArray(),
            reasoning_effort = chat.ThinkingLevel switch
            {
                LLMThinkingLevel.Default => null,
                LLMThinkingLevel.None => "none",
                LLMThinkingLevel.Minimal => "minimal",
                LLMThinkingLevel.Low => "low",
                LLMThinkingLevel.Medium => "medium",
                LLMThinkingLevel.High => "high",
                LLMThinkingLevel.XHigh => "xhigh",
                LLMThinkingLevel.Max => "max",
                _ => null
            },
            stream = true,
            stream_options = new { include_usage = true }
        };
        using HttpRequestMessage request = new(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(body, options: JsonOptions.s_jsoIgnoringWhenWritingNull)
        };

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        // Some local servers require a Content-Length header.
        await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
        // ResponseHeadersRead ends HttpClient's timeout at the headers. Also time out a stalled body.
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_client.Timeout);
        CancellationToken token = timeout.Token;
        LLMResponseBuilder reply = new();
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            LLMResponseBuilder.CheckError(error);
            _ = response.EnsureSuccessStatusCode();
        }

        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            // Some compatible servers ignore stream=true and return one JSON completion.
            reply.Append(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
            return reply.Finish();
        }

        Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await foreach (SseItem<string> item in SseParser.Create(stream).EnumerateAsync(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            timeout.CancelAfter(s_client.Timeout);
            if (item.Data.AsSpan().Trim().SequenceEqual("[DONE]"))
            {
                return reply.Finish();
            }

            if (!string.IsNullOrWhiteSpace(item.Data))
            {
                reply.Append(item.Data, progress);
            }
        }

        return reply.HasFinishReason ? reply.Finish() : throw new IOException("The response stream ended unexpectedly.");
    }
}
