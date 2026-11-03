namespace Islet.Core.Music;

public enum PlaybackStatus
{
    Closed,
    Opened,
    Changing,
    Stopped,
    Playing,
    Paused,
}

[Flags]
public enum MediaControls
{
    None = 0,
    PlayPause = 1,
    Next = 2,
    Previous = 4,
    Seek = 8,
}

public sealed record MediaTrack(string Title, string Artist, string Album)
{
    public static MediaTrack Empty { get; } = new(string.Empty, string.Empty, string.Empty);

    /// <summary>Identifies a track for de-duplication (case-insensitive title + artist).</summary>
    public string Key => $"{Title.Trim().ToUpperInvariant()}\u001F{Artist.Trim().ToUpperInvariant()}";

    public bool IsEmpty => string.IsNullOrWhiteSpace(Title);
}

/// <summary>
/// MUS-05: players report the position rarely, so the bar interpolates locally from the last
/// report. <see cref="Reported"/> is when the player last told us <see cref="Position"/>.
/// </summary>
public sealed record MediaTimeline(TimeSpan Position, TimeSpan Start, TimeSpan End, DateTimeOffset Reported, double Rate = 1)
{
    public TimeSpan Duration => End > Start ? End - Start : TimeSpan.Zero;

    public bool HasDuration => Duration > TimeSpan.Zero;

    public TimeSpan PositionAt(DateTimeOffset now, bool playing)
    {
        var position = Position;
        if (playing && now > Reported)
        {
            position += TimeSpan.FromTicks((long)((now - Reported).Ticks * Rate));
        }

        if (position < Start)
        {
            return Start;
        }

        return HasDuration && position > End ? End : position;
    }
}

/// <summary>One app's media session as Windows reports it (GSMTC).</summary>
public sealed record MediaSessionInfo(
    string Id,
    string AppName,
    MediaTrack Track,
    PlaybackStatus Status,
    MediaControls Controls,
    MediaTimeline? Timeline,
    long ThumbnailVersion)
{
    public bool IsPlaying => Status == PlaybackStatus.Playing;
}

/// <summary>What the source knows right now. <see cref="SystemCurrentId"/> is Windows' own pick.</summary>
public sealed record MediaSnapshot(IReadOnlyList<MediaSessionInfo> Sessions, string? SystemCurrentId)
{
    public static MediaSnapshot Empty { get; } = new([], null);
}

/// <summary>Windows media sessions (Islet.Platform implements it with GSMTC).</summary>
public interface IMediaSource
{
    MediaSnapshot Snapshot { get; }

    /// <summary>Raised on a pool thread whenever any session changes.</summary>
    event EventHandler<MediaSnapshot>? Changed;

    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync();

    Task<bool> TogglePlayPauseAsync(string sessionId);

    Task<bool> NextAsync(string sessionId);

    Task<bool> PreviousAsync(string sessionId);

    Task<bool> SeekAsync(string sessionId, TimeSpan position);

    /// <summary>Encoded thumbnail bytes (PNG/JPEG) for the session's current track, or null.</summary>
    Task<byte[]?> GetThumbnailAsync(string sessionId, CancellationToken cancellationToken);
}
