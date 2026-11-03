using Islet.Core.Music;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Music;

public class NowPlayingPolicyTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly NowPlayingPolicy _policy;

    public NowPlayingPolicyTests() => _policy = new NowPlayingPolicy(_time);

    private MediaSessionInfo Track(string title, string app = "Spotify", double seconds = 200, PlaybackStatus status = PlaybackStatus.Playing, string id = "s1") =>
        new(id, app, new MediaTrack(title, "Artist", "Album"), status, MediaControls.PlayPause,
            new MediaTimeline(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(seconds), _time.GetUtcNow()), 0);

    [Fact]
    public void A_new_track_is_announced_once()
    {
        _policy.Evaluate(Track("Song A")).ShouldBe(NowPlayingDecision.Announce);
        _policy.Evaluate(Track("Song A")).ShouldBe(NowPlayingDecision.Skip);
    }

    [Fact]
    public void Pause_and_resume_do_not_repeat_the_banner()
    {
        _policy.Evaluate(Track("Song A"));
        _policy.Evaluate(Track("Song A", status: PlaybackStatus.Paused)).ShouldBe(NowPlayingDecision.Skip);

        _policy.Evaluate(Track("Song A")).ShouldBe(NowPlayingDecision.Skip);
    }

    [Fact]
    public void The_next_track_is_announced()
    {
        _policy.Evaluate(Track("Song A"));
        _time.Advance(TimeSpan.FromMinutes(3));

        _policy.Evaluate(Track("Song B")).ShouldBe(NowPlayingDecision.Announce);
    }

    [Fact]
    public void Nothing_is_announced_while_paused_or_untitled()
    {
        _policy.Evaluate(Track("Song A", status: PlaybackStatus.Paused)).ShouldBe(NowPlayingDecision.Skip);
        _policy.Evaluate(Track("")).ShouldBe(NowPlayingDecision.Skip);
    }

    [Theory]
    [InlineData("Funny cat #shorts")]
    [InlineData("Day in my life | Reels")]
    [InlineData("TikTok compilation")]
    public void Short_form_titles_are_quiet(string title)
    {
        _policy.Evaluate(Track(title, app: "Chrome")).ShouldBe(NowPlayingDecision.Quiet);
    }

    [Fact]
    public void Short_browser_clips_are_quiet_but_short_songs_in_a_player_are_not()
    {
        _policy.Evaluate(Track("Clip", app: "Chrome", seconds: 45)).ShouldBe(NowPlayingDecision.Quiet);
        _policy.Evaluate(Track("Interlude", app: "Spotify", seconds: 45)).ShouldBe(NowPlayingDecision.Announce);
    }

    [Fact]
    public void Rapid_track_churn_goes_quiet_for_that_session()
    {
        _policy.Evaluate(Track("v1", app: "Chrome", seconds: 300)).ShouldBe(NowPlayingDecision.Announce);
        _time.Advance(TimeSpan.FromSeconds(10));
        _policy.Evaluate(Track("v2", app: "Chrome", seconds: 300)).ShouldBe(NowPlayingDecision.Announce);
        _time.Advance(TimeSpan.FromSeconds(10));
        _policy.Evaluate(Track("v3", app: "Chrome", seconds: 300)).ShouldBe(NowPlayingDecision.Quiet);
        _time.Advance(TimeSpan.FromSeconds(10));
        _policy.Evaluate(Track("v4", app: "Chrome", seconds: 300)).ShouldBe(NowPlayingDecision.Quiet);
    }

    [Fact]
    public void Quiet_ends_after_the_feed_stops_churning()
    {
        foreach (var n in new[] { "a", "b", "c" })
        {
            _policy.Evaluate(Track(n, app: "Chrome", seconds: 300));
            _time.Advance(TimeSpan.FromSeconds(5));
        }

        _time.Advance(TimeSpan.FromMinutes(3));

        _policy.Evaluate(Track("A real song", app: "Chrome", seconds: 240)).ShouldBe(NowPlayingDecision.Announce);
    }

    [Fact]
    public void Scrolling_shorts_for_a_minute_produces_no_banners()
    {
        var banners = 0;
        for (var i = 0; i < 20; i++)
        {
            if (_policy.Evaluate(Track($"Short {i}", app: "Chrome", seconds: 30)) == NowPlayingDecision.Announce)
            {
                banners++;
            }

            _time.Advance(TimeSpan.FromSeconds(3));
        }

        banners.ShouldBe(0);
    }
}
