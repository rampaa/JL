using System.Net;
using System.Text;
using System.Text.Json;
using JL.Core.Config;
using JL.Core.External.LLM;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace JL.Core.Tests;

[TestFixture]
#pragma warning disable CA1812 // Avoid uninstantiated internal classes
internal sealed class LLMTests
#pragma warning restore CA1812 // Avoid uninstantiated internal classes
{
    [Test]
    public void PromptUsesSelectedOccurrence()
    {
        const string text = "猫がいる。白い猫が走る！犬もいる。";
        string prompt = LLMPrompt.Format(LLMPrompt.DefaultTemplate, text, text.LastIndexOf('猫'), 1);
        Assert.That(prompt, Is.EqualTo("Using English, explain the usage of \"猫\" in the sentence \"白い猫が走る！\", for a language learner."));
    }

    [Test]
    public void MigratesSavedPromptTemplatesOnlyOnceAcrossProfiles()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE setting (profile_id INTEGER, name TEXT, value TEXT, PRIMARY KEY (profile_id, name));
            INSERT INTO setting VALUES (1, 'LLMExplainPrompt', 'In {y}, explain {x} and repeat {x}.'),
                                       (2, 'LLMExplainPrompt', '{y}'),
                                       (2, 'OtherSetting', '{x}');
            """;
        _ = command.ExecuteNonQuery();

        ConfigDBManager.MigrateLLMPromptPlaceholders(connection);
        ConfigDBManager.InsertSetting(connection, "LLMExplainPrompt", "Literal {x} and {y}", 3);
        ConfigDBManager.MigrateLLMPromptPlaceholders(connection);

        command.CommandText = "SELECT value FROM setting WHERE profile_id > 0 ORDER BY profile_id, name;";
        using SqliteDataReader reader = command.ExecuteReader();
        List<string> values = [];
        while (reader.Read())
        {
            values.Add(reader.GetString(0));
        }

        string[] expected = ["In {sentence}, explain {word} and repeat {word}.", "{sentence}", "{x}", "Literal {x} and {y}"];
        Assert.That(values, Is.EqualTo(expected));
    }

    [Test]
    public void PromptDoesNotExpandBracesInCapturedText()
    {
        const string text = "前。\r\n「a{sentence}b{word}」";
        string prompt = LLMPrompt.Format("{word} / {sentence} / {word} / {other}", text, 6, "{sentence}".Length);
        Assert.That(prompt, Is.EqualTo("{sentence} / a{sentence}b{word} / {sentence} / {other}"));
    }

    [Test]
    public void PromptIncludesSentencesSpannedByTheSelection()
    {
        const string text = "前。朝です。夜です。次。";
        string prompt = LLMPrompt.Format("{sentence}", text, 3, 4);
        Assert.That(prompt, Is.EqualTo("朝です。夜です。"));
    }

    [TestCase("http://127.0.0.1:9931", LLMClient.DefaultUrl)]
    [TestCase(LLMClient.DefaultUrl, LLMClient.DefaultUrl)]
    [TestCase("https://example.com/api/v1/", "https://example.com/api/v1/chat/completions")]
    [TestCase("https://example.com/custom/chat?version=1", "https://example.com/custom/chat?version=1")]
    public void EndpointSupportsBaseAndFullAddresses(string address, string expected)
    {
        Assert.That(LLMClient.TryGetEndpoint(address, out Uri? endpoint), Is.True);
        Assert.That(endpoint, Is.EqualTo(new Uri(expected)));
    }

    [TestCase("invalid")]
    [TestCase("file:///some/file")]
    [TestCase("https://user:key@example.com/")]
    public void InvalidServerIsRejected(string address)
    {
        Assert.That(LLMClient.TryGetEndpoint(address, out _), Is.False);
    }

    [TestCase("")]
    [TestCase("test-key")]
    public async Task ChatRequestIncludesOnlyThisConversationAndOptionalBearerKey(string key)
    {
        using TestHandler handler = new("""{"choices":[{"message":{"role":"assistant","content":"説明"}}]}""");
        using HttpClient client = new(handler);
        LLMChat chat = new("猫")
        {
            Messages =
            {
                new LLMMessage("user", "猫"),
                new LLMMessage("assistant", "A cat") { Thinking = "Private", Usage = new LLMUsage(12, 8, 20, 4096, 20, false), Truncated = true },
                new LLMMessage("user", "Pronunciation?")
            }
        };

        LLMMessage answer = await LLMClient.CompleteChat(client, new Uri(LLMClient.DefaultUrl), "test-model", key, chat, null, CancellationToken.None).ConfigureAwait(false);

        Assert.That(answer.Content, Is.EqualTo("説明"));
        Assert.That(handler.Method, Is.EqualTo(HttpMethod.Post));
        Assert.That(handler.Address, Is.EqualTo(new Uri(LLMClient.DefaultUrl)));
        Assert.That(handler.Authorization, Is.EqualTo(key.Length is 0 ? null : $"Bearer {key}"));
        Assert.That(client.DefaultRequestHeaders.Authorization, Is.Null);
        using JsonDocument body = JsonDocument.Parse(handler.Body);
        Assert.That(body.RootElement.GetProperty("model").GetString(), Is.EqualTo("test-model"));
        Assert.That(body.RootElement.GetProperty("reasoning_effort").GetString(), Is.EqualTo("low"));
        Assert.That(body.RootElement.GetProperty("stream").GetBoolean(), Is.True);
        Assert.That(body.RootElement.GetProperty("stream_options").GetProperty("include_usage").GetBoolean(), Is.True);
        JsonElement history = body.RootElement.GetProperty("messages");
        Assert.That(history.GetArrayLength(), Is.EqualTo(3));
        for (int i = 0; i < chat.Messages.Count; i++)
        {
            Assert.That(history[i].EnumerateObject().Count(), Is.EqualTo(2));
            Assert.That(history[i].GetProperty("role").GetString(), Is.EqualTo(chat.Messages[i].Role));
            Assert.That(history[i].GetProperty("content").GetString(), Is.EqualTo(chat.Messages[i].Content));
        }
    }

    [Test]
    public async Task ExplicitServerDefaultOmitsThinkingLevel()
    {
        using TestHandler handler = new("""{"choices":[{"message":{"content":"Answer"}}]}""");
        using HttpClient client = new(handler);
        LLMChat chat = new("Test") { ThinkingLevel = LLMThinkingLevel.Default, Messages = { new LLMMessage("user", "Test") } };
        _ = await LLMClient.CompleteChat(client, new Uri(LLMClient.DefaultUrl), "local", "", chat, null, CancellationToken.None).ConfigureAwait(false);
        using JsonDocument body = JsonDocument.Parse(handler.Body);
        Assert.That(body.RootElement.TryGetProperty("reasoning_effort", out _), Is.False);
    }

    [TestCase("not json")]
    [TestCase("""{"choices":[]}""")]
    [TestCase("""{"choices":[{"message":{"content":null}}]}""")]
    public async Task EmptyOrMalformedResponsesFail(string response)
    {
        using TestHandler handler = new(response);
        using HttpClient client = new(handler);
        _ = await Assert.ThrowsAsync<JsonException>(() => Request(client)).ConfigureAwait(false);
    }

    private static Task<LLMMessage> Request(HttpClient client, IProgress<LLMMessage>? progress = null, CancellationToken token = default)
    {
        LLMChat chat = new("Test") { ThinkingLevel = LLMThinkingLevel.High, Messages = { new LLMMessage("user", "Test") } };
        return LLMClient.CompleteChat(client, new Uri(LLMClient.DefaultUrl), "local", "", chat, progress, token);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StreamingReportsProgressBeforeCompletionAndCanBeStopped(bool cancel)
    {
        using PausedStream stream = new();
        using StreamContent content = new(stream);
        content.Headers.ContentType = new("text/event-stream");
        using TestHandler handler = new("") { Content = content };
        using HttpClient client = new(handler);
        using CancellationTokenSource stop = new(TimeSpan.FromSeconds(5));
        TaskCompletionSource<LLMMessage> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<LLMMessage> result = Request(client, new Progress<LLMMessage>(m => first.TrySetResult(m)), stop.Token);
        LLMMessage preview = await first.Task.WaitAsync(stop.Token).ConfigureAwait(false);
        Assert.That(preview.Content, Is.EqualTo("白い"));
        Assert.That(preview.Thinking, Is.EqualTo("Idea"));
        Assert.That(result.IsCompleted, Is.False);
        if (cancel)
        {
            await stop.CancelAsync().ConfigureAwait(false);
            _ = await Assert.CatchAsync<OperationCanceledException>(() => result).ConfigureAwait(false);
            return;
        }

        stream.Resume.SetResult();
        LLMMessage answer = await result.ConfigureAwait(false);
        Assert.That(answer.Content, Is.EqualTo("白い猫"));
        Assert.That(answer.Thinking, Is.EqualTo("Idea"));
        Assert.That(answer.Truncated, Is.True);
        Assert.That(answer.Usage, Is.EqualTo(new LLMUsage(17, 4, 21, 1024, 52.5, false)));
        using JsonDocument body = JsonDocument.Parse(handler.Body);
        Assert.That(body.RootElement.GetProperty("reasoning_effort").GetString(), Is.EqualTo("high"));
    }

    [Test]
    public async Task SplitThinkingTagsAndSeparateUsageChunk()
    {
        const string events = """
            : hello

            data: {"choices":[{"delta":{"role":"assistant"}}]}

            data: {"choices":[{"delta":{"content":" <thi"}}]}

            data: {"choices":[{"delta":{"content":"nk>one</th"}}]}

            data: {"choices":[{"delta":{"content":"ink> **two**"},"finish_reason":"stop"}]}

            data: {"choices":[],"usage":{"prompt_tokens":100,"completion_tokens":32}}

            data: [DONE]


            """;
        using TestHandler handler = new(events, "text/event-stream");
        using HttpClient client = new(handler);
        LLMMessage message = await Request(client).ConfigureAwait(false);
        Assert.That(message.Content, Is.EqualTo("**two**"));
        Assert.That(message.Thinking, Is.EqualTo("one"));
        Assert.That(message.Usage?.TotalTokens, Is.EqualTo(132));
        Assert.That(message.Usage?.IsRequestAverage, Is.True);
        Assert.That(message.Usage?.TokensPerSecond, Is.Positive);
    }

    [Test]
    public async Task LlamaTimingsIncludeCachedTokens()
    {
        using TestHandler handler = new("""
            {"choices":[{"message":{"content":"answer","reasoning":"thought"}}],
             "timings":{"cache_n":236,"prompt_n":1,"predicted_n":35,"predicted_per_second":52.9},"n_ctx":4096}
            """);
        using HttpClient client = new(handler);
        LLMMessage message = await Request(client).ConfigureAwait(false);
        Assert.That(message.Thinking, Is.EqualTo("thought"));
        Assert.That(message.Usage, Is.EqualTo(new LLMUsage(237, 35, 272, 4096, 52.9, false)));
    }

    [TestCase("local", """{"data":[{"id":"model.gguf","meta":{"n_ctx":8192,"n_ctx_train":131072}}]}""", 8192)]
    [TestCase("b", """{"data":[{"id":"a","context_length":4096},{"id":"b","context_length":32768}]}""", 32768)]
    [TestCase("local", """{"data":[{"id":"other","meta":{"n_ctx_train":131072}}]}""", null)]
    [TestCase("local", "not supported", null)]
    public async Task LocalModelLookupUsesActiveContextOnly(string model, string data, int? expected)
    {
        using TestHandler handler = new(data);
        using HttpClient client = new(handler);
        int? length = await LLMClient.TryGetContextLength(client, new Uri(LLMClient.DefaultUrl), model, "test", CancellationToken.None).ConfigureAwait(false);
        Assert.That(length, Is.EqualTo(expected));
        Assert.That(handler.Address, Is.EqualTo(new Uri("http://127.0.0.1:9931/v1/models")));
        Assert.That(handler.Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(handler.Authorization, Is.EqualTo("Bearer test"));
    }

    [TestCase("https://example.com/v1/chat/completions")]
    [TestCase("http://127.0.0.1:9931/custom/chat")]
    [TestCase("http://127.0.0.1:9931/v1/chat/completions?version=1")]
    public async Task CustomOrRemoteEndpointsDoNotGetMetadataRequests(string endpoint)
    {
        using TestHandler handler = new("");
        using HttpClient client = new(handler);
        int? length = await LLMClient.TryGetContextLength(client, new Uri(endpoint), "local", "test", CancellationToken.None).ConfigureAwait(false);
        Assert.That(length, Is.Null);
        Assert.That(handler.Method, Is.Null);
    }

    [Test]
    public async Task DroppedStreamIsNotTreatedAsComplete()
    {
        using TestHandler handler = new("data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n", "text/event-stream");
        using HttpClient client = new(handler);
        _ = await Assert.ThrowsAsync<IOException>(() => Request(client)).ConfigureAwait(false);
    }

    [TestCase(HttpStatusCode.BadRequest, "application/json", "{\"error\":{\"code\":\"context_length_exceeded\"}}")]
    [TestCase(HttpStatusCode.OK, "text/event-stream", "data: {\"error\":{\"type\":\"exceed_context_size_error\"}}\n\n")]
    public async Task ContextLimitReportedForBothHttpAndStreamErrors(HttpStatusCode code, string mediaType, string data)
    {
        using TestHandler handler = new(data, mediaType, code);
        using HttpClient client = new(handler);
        LLMException? error = await Assert.ThrowsAsync<LLMException>(() => Request(client)).ConfigureAwait(false);
        Assert.That(error?.Message, Does.Contain("context window"));
    }

    [Test]
    public async Task ContextErrorShowsReportedCountsWithoutEchoingRawError()
    {
        using TestHandler handler = new("""
            {"error":{"type":"exceed_context_size_error","message":"sensitive prompt","n_prompt_tokens":988,"n_ctx":512}}
            """, status: HttpStatusCode.BadRequest);
        using HttpClient client = new(handler);
        LLMException? error = await Assert.ThrowsAsync<LLMException>(() => Request(client)).ConfigureAwait(false);
        Assert.That(error?.Message, Does.Contain("988").And.Contain("512").And.Not.Contain("sensitive prompt"));
    }

    [TestCase("""{"error":{"message":"unsupported reasoning_effort"}}""", "Default")]
    [TestCase("""{"choices":[{"message":{"reasoning_content":"thinking"},"finish_reason":"length"}]}""", "token limit")]
    public async Task NoAnswerHasActionableRetryHint(string data, string hint)
    {
        using TestHandler handler = new(data);
        using HttpClient client = new(handler);
        LLMException? error = await Assert.ThrowsAsync<LLMException>(() => Request(client)).ConfigureAwait(false);
        Assert.That(error?.Message, Does.Contain(hint));
    }

    [Test]
    public void ExistingChatsInheritDefaultAndRememberLevelAndReplyDetails()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE llm_chat (id INTEGER PRIMARY KEY, profile_id INTEGER, title TEXT, messages TEXT);
            INSERT INTO llm_chat VALUES (1, 1, 'cat', '[{"role":"user","content":"猫"}]');
            """;
        _ = command.ExecuteNonQuery();
        LLMChatDBUtils.EnsureChatColumns(connection);
        LLMChatDBUtils.EnsureChatColumns(connection);
        LLMChat chat = LLMChatDBUtils.Load(connection, 1).Single();
        Assert.That(chat.ThinkingLevel, Is.EqualTo(LLMThinkingLevel.Low));
        chat.ThinkingLevel = LLMThinkingLevel.None;
        chat.Messages.Add(new LLMMessage("assistant", "Cat") { Thinking = "Note", Usage = new LLMUsage(2, 3, 5, null, 12.3, true), Truncated = true });
        LLMChatDBUtils.Save(connection, 1, chat);
        LLMChat restored = LLMChatDBUtils.Load(connection, 1, LLMThinkingLevel.High).Single();
        Assert.That(restored.ThinkingLevel, Is.EqualTo(LLMThinkingLevel.None));
        Assert.That(restored.Messages, Is.EqualTo(chat.Messages));
    }

    [Test]
    public void ChatOrderFollowsMessageActivityAcrossReopens()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE llm_chat (id INTEGER PRIMARY KEY, profile_id INTEGER, title TEXT, messages TEXT, thinking_level TEXT);
            INSERT INTO llm_chat VALUES
                (1, 1, 'first', '[{"role":"user","content":"1"}]', 'Low'),
                (2, 1, 'second', '[{"role":"user","content":"2"}]', 'Medium'),
                (3, 1, 'third', '[{"role":"user","content":"3"}]', 'High');
            """;
        _ = command.ExecuteNonQuery();
        LLMChatDBUtils.EnsureChatColumns(connection);
        List<LLMChat> chats = LLMChatDBUtils.Load(connection, 1);
        string[] expected = ["first", "second", "third"];
        Assert.That(chats.Select(static c => c.Title), Is.EqualTo(expected));

        chats[0].Messages.Add(new LLMMessage("assistant", "Answer"));
        LLMChatDBUtils.Save(connection, 1, chats[0]);
        chats[1].ThinkingLevel = LLMThinkingLevel.None;
        LLMChatDBUtils.Save(connection, 1, chats[1], updateRecency: false);
        chats = LLMChatDBUtils.Load(connection, 1);
        expected = ["second", "third", "first"];
        Assert.That(chats.Select(static c => c.Title), Is.EqualTo(expected));
        Assert.That(chats[0].ThinkingLevel, Is.EqualTo(LLMThinkingLevel.None));

        LLMChat next = new("fourth") { Messages = { new LLMMessage("user", "4") } };
        LLMChatDBUtils.Save(connection, 1, next);
        chats[2].Messages.Add(new LLMMessage("user", "Follow-up"));
        LLMChatDBUtils.Save(connection, 1, chats[2]);
        LLMChatDBUtils.EnsureChatColumns(connection);
        chats = LLMChatDBUtils.Load(connection, 1);
        expected = ["second", "third", "fourth", "first"];
        Assert.That(chats.Select(static c => c.Title), Is.EqualTo(expected));
        Assert.That(chats[^1].Id, Is.EqualTo(1));
    }

    [Test]
    public void DamagedChatDoesNotPreventOtherChatsFromOpening()
    {
        using SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = LLMChatDBUtils.CreateTableQuery + """
            INSERT INTO llm_chat (profile_id, title, messages) VALUES (1, 'Broken', '{'), (1, 'Missing message', '[null]');
            """;
        _ = command.ExecuteNonQuery();
        LLMChat chat = new("猫") { Messages = { new LLMMessage("user", "猫とは？") } };
        LLMChatDBUtils.Save(connection, 1, chat);

        Assert.That(LLMChatDBUtils.Load(connection, 1).Single().Messages, Is.EqualTo(chat.Messages));
    }

    [Test]
    public void ChatsPersistSeparatelyByProfileAndCanBeDeleted()
    {
        using SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE profile (id INTEGER PRIMARY KEY);
            INSERT INTO profile VALUES (1), (2);
            """ + LLMChatDBUtils.CreateTableQuery;
        _ = command.ExecuteNonQuery();

        LLMChat first = new("猫") { Messages = { new LLMMessage("user", "猫とは？") } };
        LLMChat second = new("犬") { Messages = { new LLMMessage("user", "犬とは？") } };
        LLMChatDBUtils.Save(connection, 1, first);
        LLMChatDBUtils.Save(connection, 1, second);
        first.Messages.Add(new LLMMessage("assistant", "A cat"));
        LLMChatDBUtils.Save(connection, 1, first);

        List<LLMChat> saved = LLMChatDBUtils.Load(connection, 1);
        Assert.That(LLMChatDBUtils.HasChats(connection, 1), Is.True);
        Assert.That(LLMChatDBUtils.HasChats(connection, 2), Is.False);
        Assert.That(saved, Has.Count.EqualTo(2));
        Assert.That(saved[0].Title, Is.EqualTo(second.Title));
        Assert.That(saved[0].Messages, Is.EqualTo(second.Messages));
        Assert.That(saved[1].Messages, Is.EqualTo(first.Messages));
        Assert.That(LLMChatDBUtils.Load(connection, 2), Is.Empty);
        LLMChatDBUtils.Delete(connection, 2, first.Id!.Value);
        Assert.That(LLMChatDBUtils.Load(connection, 1), Has.Count.EqualTo(2));
        LLMChatDBUtils.Delete(connection, 1, first.Id.Value);
        Assert.That(LLMChatDBUtils.Load(connection, 1).Single().Title, Is.EqualTo("犬"));
        command.CommandText = "DELETE FROM profile WHERE id = 1;";
        _ = command.ExecuteNonQuery();
        Assert.That(LLMChatDBUtils.HasChats(connection, 1), Is.False);
        Assert.That(LLMChatDBUtils.Load(connection, 1), Is.Empty);
    }

    private sealed class PausedStream() : MemoryStream(Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"Idea\",\"content\":\"白い\"}}]}\n\n"))
    {
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position < Length)
            {
                return await base.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }

            await Resume.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            const string tail = """
                data: {"choices":[{"delta":{"content":"猫"},"finish_reason":"length"}],"timings":{"predicted_per_second":52.5}}

                data: {"choices":[],"usage":{"prompt_tokens":17,"completion_tokens":4,"total_tokens":21},"context_length":1024}

                data: [DONE]


                """;
            return Encoding.UTF8.GetBytes(tail, buffer.Span);
        }
    }

    private sealed class TestHandler(string response, string mediaType = "application/json", HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public HttpContent? Content { get; init; }
        public string? Authorization { get; private set; }
        public HttpMethod? Method { get; private set; }
        public Uri? Address { get; private set; }
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            Method = request.Method;
            Address = request.RequestUri;
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return new HttpResponseMessage(status) { Content = Content ?? new StringContent(response, Encoding.UTF8, mediaType) };
        }
    }
}
