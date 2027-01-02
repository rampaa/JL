using System.Collections.ObjectModel;
using System.Text.Json;
using JL.Core.External.LLM;
using JL.Core.Frontend;
using JL.Core.Utilities;
using Microsoft.Data.Sqlite;

namespace JL.Core.Config;

public static class LLMChatDBUtils
{
    internal const string CreateTableQuery =
        """
        CREATE TABLE IF NOT EXISTS llm_chat
        (
            id INTEGER NOT NULL PRIMARY KEY,
            profile_id INTEGER NOT NULL,
            title TEXT NOT NULL,
            messages TEXT NOT NULL,
            thinking_level TEXT,
            activity_order INTEGER NOT NULL DEFAULT 0,
            FOREIGN KEY (profile_id) REFERENCES profile (id) ON DELETE CASCADE
        ) STRICT;
        """;

    // Allocate the next position in the same statement as the message write, even for simultaneous replies.
    private const string NextActivity = "(SELECT coalesce(max(activity_order), 0) + 1 FROM llm_chat WHERE profile_id = @profileId)";

    internal static void EnsureChatColumns(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM pragma_table_info('llm_chat') WHERE name = 'thinking_level';";
        if (command.ExecuteScalar() is null)
        {
            command.CommandText = "ALTER TABLE llm_chat ADD COLUMN thinking_level TEXT;";
            _ = command.ExecuteNonQuery();
        }

        command.CommandText = "SELECT 1 FROM pragma_table_info('llm_chat') WHERE name = 'activity_order';";
        if (command.ExecuteScalar() is null)
        {
            // Existing chats have no activity history. Keep them in creation order until used.
            command.CommandText = "ALTER TABLE llm_chat ADD COLUMN activity_order INTEGER NOT NULL DEFAULT 0;";
            _ = command.ExecuteNonQuery();
        }

        command.CommandText = "CREATE INDEX IF NOT EXISTS llm_chat_activity ON llm_chat (profile_id, activity_order);";
        _ = command.ExecuteNonQuery();
    }

    public static bool HasChats(SqliteConnection connection, int profileId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM llm_chat WHERE profile_id = @profileId LIMIT 1;";
        _ = command.Parameters.AddWithValue("@profileId", profileId);
        return command.ExecuteScalar() is not null;
    }

    public static List<LLMChat> Load(SqliteConnection connection, int profileId, LLMThinkingLevel defaultThinkingLevel = LLMClient.DefaultThinkingLevel)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, title, messages, thinking_level FROM llm_chat WHERE profile_id = @profileId ORDER BY activity_order, id;";
        _ = command.Parameters.AddWithValue("@profileId", profileId);
        using SqliteDataReader reader = command.ExecuteReader();
        List<LLMChat> chats = [];
        bool skippedChat = false;
        while (reader.Read())
        {
            try
            {
                ObservableCollection<LLMMessage>? messages = JsonSerializer.Deserialize<ObservableCollection<LLMMessage>>(reader.GetString(2), JsonOptions.DefaultJso);
                if (messages is { Count: > 0 } && messages.All(static message => message is { Role: "user" or "assistant" }))
                {
                    LLMThinkingLevel level = !reader.IsDBNull(3) && Enum.TryParse(reader.GetString(3), out LLMThinkingLevel saved) && Enum.IsDefined(saved)
                        ? saved : defaultThinkingLevel;
                    chats.Add(new LLMChat(reader.GetString(1)) { Id = reader.GetInt64(0), Messages = messages, ThinkingLevel = level });
                }
                else
                {
                    skippedChat = true;
                }
            }
            catch (JsonException)
            {
                skippedChat = true;
            }
        }

        if (skippedChat)
        {
            FrontendManager.Frontend.Notify(NotificationLevel.Warning, "Some saved LLM chats could not be read and were skipped.");
        }

        return chats;
    }

    public static void Save(SqliteConnection connection, int profileId, LLMChat chat, bool updateRecency = true)
    {
        using SqliteCommand command = connection.CreateCommand();
        _ = command.Parameters.AddWithValue("@profileId", profileId);
        _ = command.Parameters.AddWithValue("@messages", JsonSerializer.Serialize(chat.Messages, JsonOptions.s_jsoIgnoringWhenWritingNull));
        _ = command.Parameters.AddWithValue("@level", chat.ThinkingLevel.ToString());
        if (chat.Id is null)
        {
            command.CommandText = $"""
                INSERT INTO llm_chat (profile_id, title, messages, thinking_level, activity_order)
                VALUES (@profileId, @title, @messages, @level, {NextActivity}) RETURNING id;
                """;
            _ = command.Parameters.AddWithValue("@title", chat.Title);
            chat.Id = (long?)command.ExecuteScalar();
        }
        else
        {
            command.CommandText = $"""
                UPDATE llm_chat SET messages = @messages, thinking_level = @level,
                    activity_order = CASE WHEN @updateRecency THEN {NextActivity} ELSE activity_order END
                WHERE profile_id = @profileId AND id = @id;
                """;
            _ = command.Parameters.AddWithValue("@updateRecency", updateRecency);
            _ = command.Parameters.AddWithValue("@id", chat.Id);
            _ = command.ExecuteNonQuery();
        }
    }

    public static void Delete(SqliteConnection connection, int profileId, long chatId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM llm_chat WHERE profile_id = @profileId AND id = @id;";
        _ = command.Parameters.AddWithValue("@profileId", profileId);
        _ = command.Parameters.AddWithValue("@id", chatId);
        _ = command.ExecuteNonQuery();
    }
}
