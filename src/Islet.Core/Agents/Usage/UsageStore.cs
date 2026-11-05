using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.Agents.Usage;

/// <summary>
/// AGT-19: Claude Code replies in SQLite (migration 11), one row per reply key, plus how far each
/// transcript has been read. Kept 90 days. Holds numbers, model ids and project folder names only.
/// </summary>
public sealed class UsageStore(IIsletDatabase database)
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(90);

    public static StorageMigration Migration { get; } = new(11, "agent-usage", """
        CREATE TABLE usage_replies (
            key         TEXT PRIMARY KEY,
            at_utc      TEXT NOT NULL,
            model       TEXT NOT NULL,
            project     TEXT NOT NULL,
            input       INTEGER NOT NULL,
            output      INTEGER NOT NULL,
            write_5m    INTEGER NOT NULL,
            write_1h    INTEGER NOT NULL,
            cache_read  INTEGER NOT NULL
        );
        CREATE INDEX usage_replies_at ON usage_replies (at_utc);
        CREATE TABLE usage_files (
            path   TEXT PRIMARY KEY,
            offset INTEGER NOT NULL
        );
        """);

    public long OffsetOf(string path)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT offset FROM usage_files WHERE path = $path";
        command.Parameters.AddWithValue("$path", path);
        return command.ExecuteScalar() is long offset ? offset : 0;
    }

    /// <summary>Adds the replies (a key seen before keeps the larger numbers) and records the new offset; returns rows added or updated.</summary>
    public int Add(string path, IReadOnlyList<UsageReply> replies, long offset)
    {
        ArgumentNullException.ThrowIfNull(replies);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var added = 0;
        foreach (var r in replies)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO usage_replies (key, at_utc, model, project, input, output, write_5m, write_1h, cache_read)
                VALUES ($key, $at, $model, $project, $input, $output, $w5, $w1, $read)
                ON CONFLICT (key) DO UPDATE SET
                    input = max(input, excluded.input), output = max(output, excluded.output),
                    write_5m = max(write_5m, excluded.write_5m), write_1h = max(write_1h, excluded.write_1h),
                    cache_read = max(cache_read, excluded.cache_read)
                """;
            command.Parameters.AddWithValue("$key", r.Key);
            command.Parameters.AddWithValue("$at", Format(r.At));
            command.Parameters.AddWithValue("$model", r.Model);
            command.Parameters.AddWithValue("$project", r.Project);
            command.Parameters.AddWithValue("$input", r.Input);
            command.Parameters.AddWithValue("$output", r.Output);
            command.Parameters.AddWithValue("$w5", r.CacheWrite5m);
            command.Parameters.AddWithValue("$w1", r.CacheWrite1h);
            command.Parameters.AddWithValue("$read", r.CacheRead);
            added += command.ExecuteNonQuery();
        }

        using (var save = connection.CreateCommand())
        {
            save.Transaction = transaction;
            save.CommandText = "INSERT INTO usage_files (path, offset) VALUES ($path, $offset) ON CONFLICT (path) DO UPDATE SET offset = $offset";
            save.Parameters.AddWithValue("$path", path);
            save.Parameters.AddWithValue("$offset", offset);
            save.ExecuteNonQuery();
        }

        transaction.Commit();
        return added;
    }

    /// <summary>Replies since <paramref name="since"/>, oldest first.</summary>
    public List<UsageReply> Since(DateTimeOffset since)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, at_utc, model, project, input, output, write_5m, write_1h, cache_read FROM usage_replies WHERE at_utc >= $since ORDER BY at_utc";
        command.Parameters.AddWithValue("$since", Format(since));
        using var reader = command.ExecuteReader();
        var replies = new List<UsageReply>();
        while (reader.Read())
        {
            replies.Add(new UsageReply(reader.GetString(0), DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                reader.GetString(2), reader.GetString(3), reader.GetInt64(4), reader.GetInt64(5), reader.GetInt64(6), reader.GetInt64(7), reader.GetInt64(8)));
        }

        return replies;
    }

    public int Prune(DateTimeOffset now)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM usage_replies WHERE at_utc < $cutoff";
        command.Parameters.AddWithValue("$cutoff", Format(now - KeepFor));
        return command.ExecuteNonQuery();
    }

    private static string Format(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
