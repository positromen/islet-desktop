namespace Islet.Core.Music;

public enum NowPlayingDecision
{
    /// <summary>Nothing new to say (not playing, same track, empty title).</summary>
    Skip,

    Announce,

    /// <summary>ACT-13 Quiet Feed: a short-form feed; the music view still shows it, no banner.</summary>
    Quiet,
}

/// <summary>
/// MUS-17/18 + ACT-13: decides when a "Now playing" activity appears. Each track is announced once
/// (pause/resume doesn't repeat it). Short-form feeds stay quiet: Shorts/Reels/TikTok titles,
/// browser clips under 90 s, or a session that changes track 3+ times within a minute.
/// </summary>
public sealed class NowPlayingPolicy(TimeProvider time)
{
    public static readonly TimeSpan ShortClip = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan ChurnWindow = TimeSpan.FromSeconds(60);
    public const int ChurnLimit = 3;
    public static readonly TimeSpan ChurnQuiet = TimeSpan.FromMinutes(2);

    private static readonly string[] FeedWords = ["#shorts", "shorts", "#reels", "reels", "tiktok", "#fyp"];
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Chrome", "Edge", "Firefox", "Brave", "Opera", "Zen", "Vivaldi", "Arc",
    };

    private readonly Dictionary<string, List<DateTimeOffset>> _changes = [];
    private readonly Dictionary<string, DateTimeOffset> _quietUntil = [];
    private string? _lastKey;

    public NowPlayingDecision Evaluate(MediaSessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsPlaying || session.Track.IsEmpty)
        {
            return NowPlayingDecision.Skip;
        }

        var key = $"{session.Id}\u001F{session.Track.Key}";
        if (key == _lastKey)
        {
            return NowPlayingDecision.Skip;
        }

        _lastKey = key;
        var now = time.GetUtcNow();
        var changes = _changes.TryGetValue(session.Id, out var list) ? list : _changes[session.Id] = [];
        changes.RemoveAll(t => now - t > ChurnWindow);
        changes.Add(now);
        if (changes.Count >= ChurnLimit)
        {
            _quietUntil[session.Id] = now + ChurnQuiet;
        }

        return IsFeed(session, now) ? NowPlayingDecision.Quiet : NowPlayingDecision.Announce;
    }

    private bool IsFeed(MediaSessionInfo session, DateTimeOffset now)
    {
        if (_quietUntil.TryGetValue(session.Id, out var until) && now < until)
        {
            return true;
        }

        var text = $"{session.Track.Title} {session.Track.Artist}";
        if (FeedWords.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return Browsers.Contains(session.AppName)
            && session.Timeline is { HasDuration: true } t
            && t.Duration < ShortClip;
    }
}
