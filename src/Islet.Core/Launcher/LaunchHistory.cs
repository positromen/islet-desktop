using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.Launcher;

/// <summary>
/// TLS-23 recency: how often and when each target was opened from the launcher (migration 9).
/// Only targets are kept, never what was typed.
/// </summary>
public sealed class LaunchHistory(IIsletDatabase database)
{
    public static StorageMigration Migration { get; } = new(9, "launcher", """
        CREATE TABLE launch_history (
            target   TEXT PRIMARY KEY,
            count    INTEGER NOT NULL,
            last_utc TEXT NOT NULL
        );
        """);

    public Dictionary<string, LaunchStats> Load()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT target, count, last_utc FROM launch_history";
        using var reader = command.ExecuteReader();
        var history = new Dictionary<string, LaunchStats>(StringComparer.Ordinal);
        while (reader.Read())
        {
            history[reader.GetString(0)] = new LaunchStats(reader.GetInt32(1), DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal));
        }

        return history;
    }

    public void Record(string target, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrEmpty(target);
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO launch_history (target, count, last_utc) VALUES ($target, 1, $t)
            ON CONFLICT (target) DO UPDATE SET count = count + 1, last_utc = $t
            """;
        command.Parameters.AddWithValue("$target", target);
        command.Parameters.AddWithValue("$t", at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public void Clear()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM launch_history";
        command.ExecuteNonQuery();
    }
}
