using System.Globalization;
using Islet.Core.Activities;
using Islet.Core.Music;
using Microsoft.Extensions.Logging;

namespace Islet.App.Music;

/// <summary>MUS-17/18, ACT-01, ACT-13: turns track changes into "Now playing" activities.</summary>
public sealed class NowPlayingAnnouncer(MusicService music, IActivityEngine activities, TimeProvider time, ILogger<NowPlayingAnnouncer> logger) : IDisposable
{
    public const string ActivityId = "music.nowplaying";
    private static readonly TimeSpan OnScreen = TimeSpan.FromSeconds(4);

    private readonly NowPlayingPolicy _policy = new(time);

    public void Start() => music.Changed += OnChanged;

    public void Dispose() => music.Changed -= OnChanged;

    private void OnChanged(object? sender, EventArgs e)
    {
        if (music.Current is not { } session)
        {
            return;
        }

        switch (_policy.Evaluate(session))
        {
            case NowPlayingDecision.Announce:
                var accent = music.CurrentArtwork?.Accent;
                activities.Post(new ActivityRequest(
                    ActivityId,
                    "music",
                    ActivityPriority.Normal,
                    session.Track.Title,
                    string.IsNullOrWhiteSpace(session.Track.Artist) ? session.AppName : session.Track.Artist,
                    "",
                    accent is { } c ? string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}") : null,
                    OnScreen,
                    CoalesceKey: ActivityId,
                    Banner: new ActivityBanner(BannerKind.NowPlaying, session.Track.Title, string.IsNullOrWhiteSpace(session.Track.Artist) ? session.AppName : session.Track.Artist)));
                logger.LogInformation("Now playing from {App}", session.AppName);
                break;
            case NowPlayingDecision.Quiet:
                logger.LogDebug("Quiet Feed: no banner for a short-form clip from {App}", session.AppName);
                break;
            default:
                break;
        }
    }
}
