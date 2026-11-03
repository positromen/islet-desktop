using System.Globalization;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Music.Lyrics;

/// <summary>
/// MUS-08: lyrics from the SQLite cache first, then LRCLIB when the owner has lyrics switched on.
/// "Not found" is cached for a week so the service isn't asked again for every play. Offline
/// playback uses the cache only.
/// </summary>
public sealed class LyricsService(IIsletDatabase database, ILyricsClient client, TimeProvider time, ILogger<LyricsService> logger)
{
    public static readonly TimeSpan NotFoundRetry = TimeSpan.FromDays(7);

    public static StorageMigration Migration { get; } = new(2, "lyrics_cache", """
        CREATE TABLE lyrics_cache (
            key          TEXT PRIMARY KEY NOT NULL,
            synced       TEXT,
            plain        TEXT,
            instrumental INTEGER NOT NULL DEFAULT 0,
            found        INTEGER NOT NULL,
            fetched_utc  TEXT NOT NULL
        );
        """);

    /// <summary>Lyrics or <see cref="TrackLyrics.None"/>; <paramref name="online"/> false = cache only.</summary>
    public async Task<TrackLyrics> GetAsync(MediaTrack track, TimeSpan duration, bool online, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.IsEmpty)
        {
            return TrackLyrics.None;
        }

        var key = track.Key;
        var cached = Read(key);
        if (cached is { Found: true })
        {
            return cached.Value.Lyrics;
        }

        if (!online || (cached is { Found: false } miss && time.GetUtcNow() - miss.Fetched < NotFoundRetry))
        {
            return TrackLyrics.None;
        }

        try
        {
            var found = await client.FindAsync(track, duration, cancellationToken);
            Write(key, found, time.GetUtcNow());
            logger.LogInformation("Lyrics {Result}", found is null ? "not found" : found.IsSynced ? "synced" : "plain");
            return found ?? TrackLyrics.None;
        }
        catch (HttpRequestException ex)
        {
            logger.LogInformation("Lyrics unavailable offline ({Message})", ex.Message);
            return TrackLyrics.None;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("Lyrics request timed out");
            return TrackLyrics.None;
        }
    }

    private (TrackLyrics Lyrics, bool Found, DateTimeOffset Fetched)? Read(string key)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT synced, plain, instrumental, found, fetched_utc FROM lyrics_cache WHERE key = $k;";
        command.Parameters.AddWithValue("$k", key);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var lyrics = new TrackLyrics(
            LrcParser.Parse(reader.IsDBNull(0) ? null : reader.GetString(0)),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.GetInt64(2) != 0);
        return (lyrics, reader.GetInt64(3) != 0, DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture));
    }

    private void Write(string key, TrackLyrics? lyrics, DateTimeOffset now)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO lyrics_cache (key, synced, plain, instrumental, found, fetched_utc)
            VALUES ($k, $s, $p, $i, $f, $t)
            ON CONFLICT(key) DO UPDATE SET synced = $s, plain = $p, instrumental = $i, found = $f, fetched_utc = $t;
            """;
        command.Parameters.AddWithValue("$k", key);
        command.Parameters.AddWithValue("$s", (object?)ToLrc(lyrics) ?? DBNull.Value);
        command.Parameters.AddWithValue("$p", (object?)lyrics?.Plain ?? DBNull.Value);
        command.Parameters.AddWithValue("$i", lyrics?.Instrumental == true ? 1 : 0);
        command.Parameters.AddWithValue("$f", lyrics is null ? 0 : 1);
        command.Parameters.AddWithValue("$t", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    private static string? ToLrc(TrackLyrics? lyrics) => lyrics is { IsSynced: true }
        ? string.Join('\n', lyrics.Lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"[{(int)l.Time.TotalMinutes:00}:{l.Time.Seconds:00}.{l.Time.Milliseconds / 10:00}]{l.Text}")))
        : null;
}
