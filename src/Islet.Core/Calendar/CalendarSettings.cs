namespace Islet.Core.Calendar;

/// <summary>
/// One ICS feed as settings keep it: a name, a colour and an id. The address itself is a secret
/// (a "secret iCal address" lets anyone read the calendar), so it lives only in Credential
/// Manager under <see cref="SecretName"/>.
/// </summary>
public sealed record CalendarFeed
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = "Calendar";

    /// <summary>"#RRGGBB" for the event dots and the agenda bar.</summary>
    public string Color { get; set; } = "#3987E5";

    public bool Enabled { get; set; } = true;

    public string SecretName => SecretPrefix + Id;

    public const string SecretPrefix = "calendar/";
}

/// <summary>M7 calendar settings (CAL-01, CAL-02).</summary>
public sealed record CalendarSettings
{
    public const int MaxFeeds = 10;

    public IReadOnlyList<CalendarFeed> Feeds { get; set; } = [];

    /// <summary>CAL-01: the countdown beside the pill starts this many minutes before an event.</summary>
    public int CountdownMinutes { get; set; } = 30;

    public CalendarSettings Normalized() => this with
    {
        Feeds = [.. (Feeds ?? []).Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Id)).DistinctBy(f => f.Id).Take(MaxFeeds)],
        CountdownMinutes = Math.Clamp(CountdownMinutes, 5, 120),
    };

    // Records compare lists by reference; settings change detection needs the values.
    public bool Equals(CalendarSettings? other) =>
        other is not null
        && CountdownMinutes == other.CountdownMinutes
        && (Feeds ?? []).SequenceEqual(other.Feeds ?? []);

    public override int GetHashCode() => HashCode.Combine(CountdownMinutes, (Feeds ?? []).Count);
}

/// <summary>Feed addresses as people paste them.</summary>
public static class FeedAddress
{
    /// <summary>
    /// An https address for the feed, or null. "webcal://" (what calendar apps hand out) becomes
    /// https; plain http is refused, because the address is a secret and would travel in the clear.
    /// </summary>
    public static Uri? Normalize(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed["webcal://".Length..];
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(url.Host) ? url : null;
    }
}
