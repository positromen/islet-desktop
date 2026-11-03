using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Music.Lyrics;

public interface ILyricsClient
{
    /// <summary>Null when the service has no lyrics for the track; throws HttpRequestException when offline.</summary>
    Task<TrackLyrics?> FindAsync(MediaTrack track, TimeSpan duration, CancellationToken cancellationToken);
}

/// <summary>
/// MUS-08: LRCLIB (lrclib.net, free, no key). Exact lookup by title, artist, album and duration,
/// then a search fallback that picks the closest duration. Sends a descriptive User-Agent as asked.
/// </summary>
public sealed class LrclibClient(HttpClient http, ILogger<LrclibClient> logger) : ILyricsClient
{
    public static readonly Uri BaseAddress = new("https://lrclib.net/");
    public const string UserAgent = "Islet/0.1 (Windows desktop companion; synced lyrics in the island)";

    public async Task<TrackLyrics?> FindAsync(MediaTrack track, TimeSpan duration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(track);
        var q = new Dictionary<string, string>
        {
            ["track_name"] = track.Title,
            ["artist_name"] = track.Artist,
        };
        if (!string.IsNullOrWhiteSpace(track.Album))
        {
            q["album_name"] = track.Album;
        }

        if (duration > TimeSpan.Zero)
        {
            q["duration"] = Math.Round(duration.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        using (var response = await http.GetAsync(new Uri(BaseAddress, "api/get?" + Query(q)), cancellationToken))
        {
            if (response.IsSuccessStatusCode)
            {
                var exact = await response.Content.ReadFromJsonAsync(LrclibJsonContext.Default.LrclibRecord, cancellationToken);
                if (exact is not null)
                {
                    return ToLyrics(exact);
                }
            }
            else if (response.StatusCode != HttpStatusCode.NotFound)
            {
                logger.LogDebug("LRCLIB get answered {Status}", (int)response.StatusCode);
            }
        }

        var search = new Dictionary<string, string> { ["track_name"] = track.Title, ["artist_name"] = track.Artist };
        var results = await http.GetFromJsonAsync(new Uri(BaseAddress, "api/search?" + Query(search)), LrclibJsonContext.Default.LrclibRecordArray, cancellationToken) ?? [];
        var best = results
            .Where(r => r.SyncedLyrics is not null || r.PlainLyrics is not null || r.Instrumental)
            .OrderBy(r => r.SyncedLyrics is null ? 1 : 0)
            .ThenBy(r => duration > TimeSpan.Zero ? Math.Abs(r.Duration - duration.TotalSeconds) : 0)
            .FirstOrDefault(r => duration <= TimeSpan.Zero || Math.Abs(r.Duration - duration.TotalSeconds) <= 5);
        return best is null ? null : ToLyrics(best);
    }

    private static TrackLyrics ToLyrics(LrclibRecord r) => new(LrcParser.Parse(r.SyncedLyrics), r.PlainLyrics, r.Instrumental);

    private static string Query(Dictionary<string, string> values) =>
        string.Join('&', values.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));
}

public sealed record LrclibRecord(
    [property: JsonPropertyName("trackName")] string? TrackName,
    [property: JsonPropertyName("artistName")] string? ArtistName,
    [property: JsonPropertyName("duration")] double Duration,
    [property: JsonPropertyName("instrumental")] bool Instrumental,
    [property: JsonPropertyName("plainLyrics")] string? PlainLyrics,
    [property: JsonPropertyName("syncedLyrics")] string? SyncedLyrics);

[JsonSerializable(typeof(LrclibRecord))]
[JsonSerializable(typeof(LrclibRecord[]))]
internal sealed partial class LrclibJsonContext : JsonSerializerContext;
