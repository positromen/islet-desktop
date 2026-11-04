using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.Calendar;

/// <summary>The last copy of a feed, for offline use and conditional requests.</summary>
public sealed record CachedFeed(string FeedId, string Ics, string? ETag, DateTimeOffset? LastModified, DateTimeOffset FetchedAt);

/// <summary>An event made in Islet (CAL-02 "local events").</summary>
public sealed record LocalEvent(string Id, string Title, DateTimeOffset Start, DateTimeOffset End, bool AllDay, string? Location);

/// <summary>
/// CAL-02: the offline cache of each feed's text (never its address) and the local events, in
/// SQLite (migration 5).
/// </summary>
public sealed class CalendarStore(IIsletDatabase database)
{
    public static StorageMigration Migration { get; } = new(5, "calendar", """
        CREATE TABLE calendar_cache (
            feed_id       TEXT PRIMARY KEY NOT NULL,
            ics           TEXT NOT NULL,
            etag          TEXT,
            last_modified TEXT,
            fetched_utc   TEXT NOT NULL
        );
        CREATE TABLE local_events (
            id        TEXT PRIMARY KEY NOT NULL,
            title     TEXT NOT NULL,
            start_utc TEXT NOT NULL,
            end_utc   TEXT NOT NULL,
            all_day   INTEGER NOT NULL,
            location  TEXT
        );
        CREATE INDEX local_events_start ON local_events (start_utc);
        """);

    public CachedFeed? Cached(string feedId)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ics, etag, last_modified, fetched_utc FROM calendar_cache WHERE feed_id = $f";
        command.Parameters.AddWithValue("$f", feedId);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new CachedFeed(feedId, reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : Parse(reader.GetString(2)), Parse(reader.GetString(3)))
            : null;
    }

    public void SaveCache(CachedFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO calendar_cache (feed_id, ics, etag, last_modified, fetched_utc) VALUES ($f, $i, $e, $m, $t)
            ON CONFLICT (feed_id) DO UPDATE SET ics = $i, etag = $e, last_modified = $m, fetched_utc = $t
            """;
        command.Parameters.AddWithValue("$f", feed.FeedId);
        command.Parameters.AddWithValue("$i", feed.Ics);
        command.Parameters.AddWithValue("$e", (object?)feed.ETag ?? DBNull.Value);
        command.Parameters.AddWithValue("$m", feed.LastModified is { } m ? Stamp(m) : DBNull.Value);
        command.Parameters.AddWithValue("$t", Stamp(feed.FetchedAt));
        command.ExecuteNonQuery();
    }

    /// <summary>A 304: the cached text is still current.</summary>
    public void Touch(string feedId, DateTimeOffset fetchedAt)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE calendar_cache SET fetched_utc = $t WHERE feed_id = $f";
        command.Parameters.AddWithValue("$f", feedId);
        command.Parameters.AddWithValue("$t", Stamp(fetchedAt));
        command.ExecuteNonQuery();
    }

    public void RemoveCache(string feedId)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM calendar_cache WHERE feed_id = $f";
        command.Parameters.AddWithValue("$f", feedId);
        command.ExecuteNonQuery();
    }

    public void AddLocal(LocalEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO local_events (id, title, start_utc, end_utc, all_day, location) VALUES ($i, $t, $s, $e, $a, $l)
            ON CONFLICT (id) DO UPDATE SET title = $t, start_utc = $s, end_utc = $e, all_day = $a, location = $l
            """;
        command.Parameters.AddWithValue("$i", e.Id);
        command.Parameters.AddWithValue("$t", e.Title);
        command.Parameters.AddWithValue("$s", Stamp(e.Start));
        command.Parameters.AddWithValue("$e", Stamp(e.End));
        command.Parameters.AddWithValue("$a", e.AllDay ? 1 : 0);
        command.Parameters.AddWithValue("$l", (object?)e.Location ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public bool RemoveLocal(string id)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM local_events WHERE id = $i";
        command.Parameters.AddWithValue("$i", id);
        return command.ExecuteNonQuery() > 0;
    }

    /// <summary>Local events overlapping [from, to), as agenda items.</summary>
    public IReadOnlyList<AgendaItem> Local(DateTimeOffset from, DateTimeOffset to)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, title, start_utc, end_utc, all_day, location FROM local_events WHERE start_utc < $to AND end_utc > $from ORDER BY start_utc";
        command.Parameters.AddWithValue("$from", Stamp(from));
        command.Parameters.AddWithValue("$to", Stamp(to));
        using var reader = command.ExecuteReader();
        var items = new List<AgendaItem>();
        while (reader.Read())
        {
            var location = reader.IsDBNull(5) ? null : reader.GetString(5);
            items.Add(new AgendaItem(null, reader.GetString(0), reader.GetString(1), Parse(reader.GetString(2)), Parse(reader.GetString(3)), reader.GetInt64(4) != 0, location, JoinLinks.Find(location)));
        }

        return items;
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
