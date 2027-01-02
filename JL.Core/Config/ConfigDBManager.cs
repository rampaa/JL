using System.Diagnostics;
using System.Globalization;
using JL.Core.Frontend;
using JL.Core.Statistics;
using JL.Core.Utilities;
using JL.Core.Utilities.Database;
using Microsoft.Data.Sqlite;

namespace JL.Core.Config;

public static class ConfigDBManager
{
    internal const string Profile = "profile";
    internal const string Setting = "setting";
    internal const string Stats = "stats";
    internal const string TermLookupCount = "term_lookup_count";

    internal const string Name = "name";
    internal const string Value = "value";
    internal const string ProfileId = "profile_id";
    internal const string Id = "id";
    internal const string Term = "term";
    internal const string Count = "count";

    private const string GetAllSettingsQuery =
        $"""
        SELECT {Name}, {Value}
        FROM {Setting}
        WHERE {ProfileId} = @{ProfileId};
        """;

    private const string GetAllSettingsCountQuery =
        $"""
        SELECT COUNT(*)
        FROM {Setting}
        WHERE {ProfileId} = @{ProfileId};
        """;

    private const string UpdateSettingQuery =
        $"""
        UPDATE {Setting}
        SET {Value} = @{Value}
        WHERE {ProfileId} = @{ProfileId} AND {Name} = @{Name};
        """;

    private const string InsertedNewProfilesOnceV4SettingName = "InsertedNewProfilesOnceV4";
    private const string ChangedDefaultValueOfTsukikageOnceV4SettingName = "ChangedDefaultValueOfTsukikageOnceV4";
    private const string JLVersionOfLastDatabaseOptimizationSettingName = "JLVersionOfLastDatabaseOptimization";

    private static readonly string s_configsPath = Path.Join(AppInfo.ConfigPath, "Configs.sqlite");
    private static readonly string s_configsReadOnlyConnectionString = DBUtils.GetReadOnlyConnectionString(s_configsPath);

    public static void CreateDB()
    {
        bool dbExists = File.Exists(s_configsPath);
        if (dbExists)
        {
            if (File.Exists($"{s_configsPath}-journal"))
            {
                RestoreDatabase();
            }
        }
        else
        {
            _ = Directory.CreateDirectory(AppInfo.ConfigPath);
        }

        using SqliteConnection connection = DBUtils.CreateDBConnection(s_configsPath);
        using SqliteCommand command = connection.CreateCommand();

        command.CommandText =
            $"""
            CREATE TABLE IF NOT EXISTS {Profile}
            (
                {Id} INTEGER NOT NULL PRIMARY KEY,
                {Name} TEXT NOT NULL UNIQUE COLLATE NOCASE
            ) STRICT;

            CREATE TABLE IF NOT EXISTS {Setting}
            (
                {ProfileId} INTEGER NOT NULL,
                {Name} TEXT NOT NULL,
                {Value} TEXT NOT NULL,
                PRIMARY KEY ({ProfileId}, {Name}),
                FOREIGN KEY ({ProfileId}) REFERENCES {Profile} ({Id}) ON DELETE CASCADE
            ) WITHOUT ROWID, STRICT;

            CREATE TABLE IF NOT EXISTS {Stats}
            (
                {ProfileId} INTEGER NOT NULL PRIMARY KEY,
                {Value} TEXT NOT NULL,
                FOREIGN KEY ({ProfileId}) REFERENCES {Profile} ({Id}) ON DELETE CASCADE
            ) STRICT;

            CREATE TABLE IF NOT EXISTS {TermLookupCount}
            (
                {ProfileId} INTEGER NOT NULL,
                {Term} TEXT NOT NULL,
                {Count} INTEGER NOT NULL,
                PRIMARY KEY ({ProfileId}, {Term}),
                FOREIGN KEY ({ProfileId}) REFERENCES {Profile} ({Id}) ON DELETE CASCADE
            ) STRICT;

            {LLMChatDBUtils.CreateTableQuery}
            """;
        _ = command.ExecuteNonQuery();

        if (dbExists && NeedToMigrate(connection))
        {
            Migrate(connection);
        }

        bool globalProfileExists = ProfileDBUtils.ProfileExists(connection, ProfileUtils.GlobalProfileId);
        bool defaultProfileExists = ProfileDBUtils.ProfileExists(connection, ProfileUtils.DefaultProfileId);

        if (!globalProfileExists)
        {
            ProfileDBUtils.InsertProfile(connection, ProfileUtils.GlobalProfileName, ProfileUtils.GlobalProfileId);
            StatsDBUtils.InsertStats(connection, StatsUtils.LifetimeStats, ProfileUtils.GlobalProfileId);
            InsertSetting(connection, nameof(ProfileUtils.CurrentProfileId), ProfileUtils.CurrentProfileId.ToString(CultureInfo.InvariantCulture), ProfileUtils.GlobalProfileId);

            if (defaultProfileExists)
            {
                ProfileUtils.CurrentProfileId = ProfileDBUtils.GetCurrentProfileIdFromDB(connection, ProfileUtils.DefaultProfileId);
                StatsUtils.LifetimeStats = StatsDBUtils.GetStatsFromDB(connection, ProfileUtils.DefaultProfileId);
            }
        }

        LLMChatDBUtils.EnsureChatColumns(connection);
        MigrateLLMPromptPlaceholders(connection);

        if (!ProfileDBUtils.ProfileExists(connection))
        {
            ProfileDBUtils.InsertProfile(connection, ProfileUtils.DefaultProfileName, ProfileUtils.DefaultProfileId);
            StatsDBUtils.InsertStats(connection, StatsUtils.ProfileLifetimeStats, ProfileUtils.DefaultProfileId);

            InsertMpvProfile(connection);
            InsertTsukikageProfile(connection);

            InsertSetting(connection, InsertedNewProfilesOnceV4SettingName, bool.TrueString, ProfileUtils.GlobalProfileId);
            InsertSetting(connection, ChangedDefaultValueOfTsukikageOnceV4SettingName, bool.TrueString, ProfileUtils.GlobalProfileId);
        }
        else
        {
            bool insertedNewProfilesOnceV4 = GetValueFromConfigWithoutUpsert(connection, false, InsertedNewProfilesOnceV4SettingName, ProfileUtils.GlobalProfileId);
            if (!insertedNewProfilesOnceV4)
            {
                if (!ProfileDBUtils.ProfileExists(connection, ProfileUtils.MpvProfileName))
                {
                    InsertMpvProfile(connection);
                }

                if (!ProfileDBUtils.ProfileExists(connection, ProfileUtils.TsukikageProfileName))
                {
                    InsertTsukikageProfile(connection);
                    InsertSetting(connection, ChangedDefaultValueOfTsukikageOnceV4SettingName, bool.TrueString, ProfileUtils.GlobalProfileId);
                }

                InsertSetting(connection, InsertedNewProfilesOnceV4SettingName, bool.TrueString, ProfileUtils.GlobalProfileId);
            }

            bool changedDefaultValueOfTsukikageOnceV4 = GetValueFromConfigWithoutUpsert(connection, false, ChangedDefaultValueOfTsukikageOnceV4SettingName, ProfileUtils.GlobalProfileId);
            if (!changedDefaultValueOfTsukikageOnceV4)
            {
                ReadOnlySpan<int> profileIds = ProfileDBUtils.GetProfileIds(connection).AsReadOnlySpan();
                foreach (int profileId in profileIds)
                {
                    UpdateSetting(connection, nameof(CoreConfigManager.TsukikageWebSocketUri), CoreConfigManager.Instance.TsukikageWebSocketUri.OriginalString, profileId);
                }

                InsertSetting(connection, ChangedDefaultValueOfTsukikageOnceV4SettingName, bool.TrueString, ProfileUtils.GlobalProfileId);
            }
        }
    }

    internal static void MigrateLLMPromptPlaceholders(SqliteConnection connection)
    {
        const string migration = "MigratedLLMPromptPlaceholders";
        if (GetValueFromConfigWithoutUpsert(connection, false, migration, ProfileUtils.GlobalProfileId))
        {
            return;
        }

        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE setting
            SET value = replace(replace(value, '{x}', '{word}'), '{y}', '{sentence}')
            WHERE name = 'LLMExplainPrompt';
            """;
        _ = command.ExecuteNonQuery();
        InsertSetting(connection, migration, bool.TrueString, ProfileUtils.GlobalProfileId);
        transaction.Commit();
    }

    private static void InsertMpvProfile(SqliteConnection connection)
    {
        ProfileDBUtils.InsertProfile(connection, ProfileUtils.MpvProfileName);
        int mpvProfileId = ProfileDBUtils.GetProfileId(connection, ProfileUtils.MpvProfileName);
        FrontendManager.Frontend.InsertSettingsForMpvProfile(connection, mpvProfileId);
        StatsDBUtils.InsertStats(connection, new Stats(), mpvProfileId);
    }

    private static void InsertTsukikageProfile(SqliteConnection connection)
    {
        ProfileDBUtils.InsertProfile(connection, ProfileUtils.TsukikageProfileName);
        int tsukikageProfileId = ProfileDBUtils.GetProfileId(connection, ProfileUtils.TsukikageProfileName);
        FrontendManager.Frontend.InsertSettingsForTsukikageProfile(connection, tsukikageProfileId);
        StatsDBUtils.InsertStats(connection, new Stats(), tsukikageProfileId);
    }

    private static bool NeedToMigrate(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({Setting});";
        using SqliteDataReader reader = command.ExecuteReader();
        _ = reader.Read();
        return reader.GetInt32(reader.GetOrdinal("pk")) is 2;
    }

    private static void Migrate(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            PRAGMA foreign_keys = OFF;

            BEGIN TRANSACTION;

            CREATE TABLE {Setting}_new
            (
                {ProfileId} INTEGER NOT NULL,
                {Name} TEXT NOT NULL,
                {Value} TEXT NOT NULL,
                PRIMARY KEY ({ProfileId}, {Name}),
                FOREIGN KEY ({ProfileId}) REFERENCES {Profile} ({Id}) ON DELETE CASCADE
            ) WITHOUT ROWID, STRICT;

            INSERT INTO {Setting}_new ({ProfileId}, {Name}, {Value})
            SELECT {ProfileId}, {Name}, {Value} FROM {Setting};

            DROP TABLE {Setting};

            ALTER TABLE {Setting}_new RENAME TO {Setting};

            COMMIT;

            PRAGMA foreign_keys = ON;
          """;

        _ = command.ExecuteNonQuery();
    }

    private static void RestoreDatabase()
    {
        using SqliteConnection connection = CreateReadWriteDBConnection();

        // Simply opening a connection does not actually access the database file
        // In order to trigger the restoration process we need to actually retrieve something from the database
        // https://www.sqlite.org/atomiccommit.html#_hot_rollback_journals
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {Id} FROM {Profile} LIMIT 1";
        _ = command.ExecuteNonQuery();
    }

    public static SqliteConnection? CreateReadOnlyDBConnection()
    {
        return DBUtils.CreateDBConnectionForReadOnlyConnectionString(s_configsReadOnlyConnectionString);
    }

    public static SqliteConnection CreateReadWriteDBConnection()
    {
        SqliteConnection? connection = DBUtils.CreateReadWriteDBConnection(s_configsPath);
        Debug.Assert(connection is not null);
        return connection;
    }

    public static void InsertSetting(SqliteConnection connection, string settingName, string value, int? profileId = null)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            INSERT INTO {Setting} ({ProfileId}, {Name}, {Value})
            VALUES (@{ProfileId}, @{Name}, @{Value});
            """;

        _ = command.Parameters.AddWithValue($"@{ProfileId}", profileId ?? ProfileUtils.CurrentProfileId);
        _ = command.Parameters.AddWithValue($"@{Name}", settingName);
        _ = command.Parameters.AddWithValue($"@{Value}", value);
        _ = command.ExecuteNonQuery();
    }

    public static SqliteCommand CreateUpdateSettingCommand(SqliteConnection connection, int? profileId = null)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = UpdateSettingQuery;
        _ = command.Parameters.AddWithValue($"@{ProfileId}", profileId ?? ProfileUtils.CurrentProfileId);
        _ = command.Parameters.Add($"@{Name}", SqliteType.Text);
        _ = command.Parameters.Add($"@{Value}", SqliteType.Text);
        return command;
    }

    public static void UpdateSetting(SqliteConnection connection, string settingName, string? value, int? profileId = null)
    {
        Debug.Assert(value is not null);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = UpdateSettingQuery;
        _ = command.Parameters.AddWithValue($"@{ProfileId}", profileId ?? ProfileUtils.CurrentProfileId);
        _ = command.Parameters.AddWithValue($"@{Name}", settingName);
        _ = command.Parameters.AddWithValue($"@{Value}", value);
        _ = command.ExecuteNonQuery();
    }

    private static void UpdateSetting(SqliteCommand command, string settingName, string? value)
    {
        Debug.Assert(value is not null);

        command.Parameters[1].Value = settingName;
        command.Parameters[2].Value = value;
        _ = command.ExecuteNonQuery();
    }

    public static void UpdateSetting(SqliteCommand command, Dictionary<string, string> configs, string settingName, string? value)
    {
        Debug.Assert(value is not null);

        bool settingExists = configs.TryGetValue(settingName, out string? currentValue);
        if (settingExists && currentValue == value)
        {
            return;
        }

        UpdateSetting(command, settingName, value);
        if (settingExists)
        {
            configs[settingName] = value;
        }
    }

    public static void DeleteAllSettingsFromProfile(SqliteConnection connection, params ReadOnlySpan<string> excludedSettings)
    {
        using SqliteCommand command = connection.CreateCommand();

        string parameter = DBUtils.GetParameter(excludedSettings.Length + 1);

        string query =
            $"""
            DELETE FROM {Setting}
            WHERE {ProfileId} = @{ProfileId} AND {Name} NOT IN {parameter}
            """;

#pragma warning disable CA2100 // Review SQL queries for security vulnerabilities
        command.CommandText = query;
#pragma warning restore CA2100 // Review SQL queries for security vulnerabilities

        _ = command.Parameters.AddWithValue($"@{ProfileId}", ProfileUtils.CurrentProfileId);
        _ = command.Parameters.AddWithValue("@1", nameof(ProfileUtils.CurrentProfileId));
        for (int i = 0; i < excludedSettings.Length; i++)
        {
            _ = command.Parameters.AddWithValue(DBUtils.GetParameterName(i + 2), excludedSettings[i]);
        }

        _ = command.ExecuteNonQuery();
    }

    public static Dictionary<string, string> GetSettingValues(SqliteConnection connection, params ReadOnlySpan<string> settingNames)
    {
        using SqliteCommand command = connection.CreateCommand();

#pragma warning disable CA2100 // Review SQL queries for security vulnerabilities
        command.CommandText =
        $"""
        SELECT {Name}, {Value}
        FROM {Setting}
        WHERE {ProfileId} = @{ProfileId} AND {Name} IN {DBUtils.GetParameter(settingNames.Length)}
        """;
#pragma warning restore CA2100 // Review SQL queries for security vulnerabilities

        _ = command.Parameters.AddWithValue($"@{ProfileId}", ProfileUtils.CurrentProfileId);
        for (int i = 0; i < settingNames.Length; i++)
        {
            _ = command.Parameters.AddWithValue(DBUtils.GetParameterName(i + 1), settingNames[i]);
        }

        using SqliteDataReader reader = command.ExecuteReader();
        Dictionary<string, string> settings = new(settingNames.Length, StringComparer.Ordinal);
        while (reader.Read())
        {
            settings.Add(reader.GetString(0), reader.GetString(1));
        }

        return settings;
    }

    public static void CopyProfileSettings(SqliteConnection connection, int sourceProfileId, int targetProfileId)
    {
        using SqliteCommand command = connection.CreateCommand();

        command.CommandText =
            $"""
            INSERT INTO {Setting} ({ProfileId}, {Name}, {Value})
            SELECT @{nameof(targetProfileId)}, {Name}, {Value}
            FROM {Setting}
            WHERE {ProfileId} = @{nameof(sourceProfileId)}
            """;

        _ = command.Parameters.AddWithValue($"@{nameof(sourceProfileId)}", sourceProfileId);
        _ = command.Parameters.AddWithValue($"@{nameof(targetProfileId)}", targetProfileId);
        _ = command.ExecuteNonQuery();
    }

    private static T GetValueFromConfigWithoutUpsert<T>(SqliteConnection connection, T defaultValue, string configKey, int profileId) where T : struct, IConvertible, IParsable<T>
    {
        using SqliteCommand command = connection.CreateCommand();

#pragma warning disable CA2100 // Review SQL queries for security vulnerabilities
        command.CommandText =
        $"""
        SELECT {Value}
        FROM {Setting}
        WHERE {ProfileId} = @{ProfileId} AND {Name} = @{Name};
        """;
#pragma warning restore CA2100 // Review SQL queries for security vulnerabilities

        _ = command.Parameters.AddWithValue($"@{ProfileId}", profileId);
        _ = command.Parameters.AddWithValue($"@{Name}", configKey);

        using SqliteDataReader reader = command.ExecuteReader();
        string? configValue = null;
        if (reader.Read())
        {
            configValue = reader.GetString(0);
        }

        return configValue is not null && T.TryParse(configValue, CultureInfo.InvariantCulture, out T value)
            ? value
            : defaultValue;
    }

    public static T GetValueFromConfig<T>(SqliteConnection connection, Dictionary<string, string> configs, T defaultValue, string configKey) where T : struct, IConvertible, IParsable<T>
    {
        if (configs.TryGetValue(configKey, out string? configValue) && T.TryParse(configValue, CultureInfo.InvariantCulture, out T value))
        {
            return value;
        }

        if (configValue is null)
        {
            InsertSetting(connection, configKey, defaultValue.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            UpdateSetting(connection, configKey, defaultValue.ToString(CultureInfo.InvariantCulture));
        }

        return defaultValue;
    }

    public static string GetValueFromConfig(SqliteConnection connection, Dictionary<string, string> configs, string defaultValue, string configKey)
    {
        if (configs.TryGetValue(configKey, out string? configValue))
        {
            return configValue;
        }

        InsertSetting(connection, configKey, defaultValue);
        return defaultValue;
    }

    public static Dictionary<string, string> GetAllConfigs(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = GetAllSettingsQuery;
        _ = command.Parameters.AddWithValue($"@{ProfileId}", ProfileUtils.CurrentProfileId);

        using SqliteDataReader reader = command.ExecuteReader();
        if (!reader.HasRows)
        {
            return [];
        }

        Dictionary<string, string> settings = GetAllSettingDictWithCapacity(connection);
        while (reader.Read())
        {
            settings.Add(reader.GetString(0), reader.GetString(1));
        }

        return settings;
    }

    private static Dictionary<string, string> GetAllSettingDictWithCapacity(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = GetAllSettingsCountQuery;
        _ = command.Parameters.AddWithValue($"@{ProfileId}", ProfileUtils.CurrentProfileId);

        using SqliteDataReader countReader = command.ExecuteReader();
        _ = countReader.Read();
        int count = countReader.GetInt32(0);

        return new Dictionary<string, string>(count, StringComparer.Ordinal);
    }

    public static T GetValueEnumValueFromConfig<T>(SqliteConnection connection, Dictionary<string, string> configs, T defaultValue, string configKey) where T : struct, Enum
    {
        if (configs.TryGetValue(configKey, out string? configValue) && Enum.TryParse(configValue, out T value))
        {
            return value;
        }

        if (configValue is null)
        {
            InsertSetting(connection, configKey, defaultValue.ToString());
        }
        else
        {
            UpdateSetting(connection, configKey, defaultValue.ToString());
        }

        return defaultValue;
    }

    internal static void SendOptimizePragma()
    {
        DBUtils.SendOptimizePragma(s_configsPath);
    }

    public static void AnalyzeAndVacuum(SqliteConnection connection, Version jlVersion)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            SELECT {Value}
            FROM {Setting}
            WHERE {ProfileId} = @{ProfileId} AND {Name} = @{Name};
            """;

        _ = command.Parameters.AddWithValue($"@{ProfileId}", ProfileUtils.GlobalProfileId);
        _ = command.Parameters.AddWithValue($"@{Name}", JLVersionOfLastDatabaseOptimizationSettingName);

        string version = jlVersion.ToString();
        using (SqliteDataReader reader = command.ExecuteReader())
        {
            if (reader.Read() && reader.GetString(0) == version)
            {
                return;
            }
        }

        command.CommandText =
            $"""
            ANALYZE;
            VACUUM;

            INSERT INTO {Setting} ({ProfileId}, {Name}, {Value})
            VALUES (@{ProfileId}, @{Name}, @{Value})
            ON CONFLICT ({ProfileId}, {Name})
            DO UPDATE SET {Value} = excluded.{Value};
            """;

        _ = command.Parameters.AddWithValue($"@{Value}", version);
        _ = command.ExecuteNonQuery();
    }
}
