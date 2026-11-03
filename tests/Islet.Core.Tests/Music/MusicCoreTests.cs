using Islet.Core.Music;

namespace Islet.Core.Tests.Music;

public class MediaTimelineTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Playing_position_advances_from_the_last_report()
    {
        var timeline = new MediaTimeline(TimeSpan.FromSeconds(30), TimeSpan.Zero, TimeSpan.FromMinutes(3), T0);

        timeline.PositionAt(T0.AddSeconds(12.5), playing: true).ShouldBe(TimeSpan.FromSeconds(42.5));
    }

    [Fact]
    public void Paused_position_stays_put()
    {
        var timeline = new MediaTimeline(TimeSpan.FromSeconds(30), TimeSpan.Zero, TimeSpan.FromMinutes(3), T0);

        timeline.PositionAt(T0.AddMinutes(5), playing: false).ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Interpolation_drifts_less_than_a_second_over_a_three_minute_track()
    {
        // The player reports only at the start; we interpolate the whole track.
        var timeline = new MediaTimeline(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMinutes(3), T0);

        var shown = timeline.PositionAt(T0.AddSeconds(179.6), playing: true);

        (TimeSpan.FromSeconds(179.6) - shown).Duration().ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Position_is_clamped_to_the_track()
    {
        var timeline = new MediaTimeline(TimeSpan.FromSeconds(170), TimeSpan.Zero, TimeSpan.FromMinutes(3), T0);

        timeline.PositionAt(T0.AddMinutes(10), playing: true).ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public void Live_streams_without_duration_keep_counting()
    {
        var timeline = new MediaTimeline(TimeSpan.FromSeconds(5), TimeSpan.Zero, TimeSpan.Zero, T0);

        timeline.HasDuration.ShouldBeFalse();
        timeline.PositionAt(T0.AddSeconds(10), playing: true).ShouldBe(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void Track_key_ignores_case_and_spaces()
    {
        new MediaTrack(" Song ", "Artist", "A").Key.ShouldBe(new MediaTrack("song", "ARTIST ", "B").Key);
    }
}

public class SessionPickerTests
{
    private static MediaSessionInfo S(string id, PlaybackStatus status) =>
        new(id, id, new MediaTrack("t", "a", "b"), status, MediaControls.PlayPause, null, 0);

    private static MediaSnapshot Snap(string? system, params MediaSessionInfo[] sessions) => new(sessions, system);

    [Fact]
    public void Follows_the_session_that_most_recently_started_playing()
    {
        var picker = new SessionPicker();
        picker.Update(Snap("spotify", S("spotify", PlaybackStatus.Playing), S("chrome", PlaybackStatus.Paused)));
        picker.CurrentId.ShouldBe("spotify");

        picker.Update(Snap("spotify", S("spotify", PlaybackStatus.Playing), S("chrome", PlaybackStatus.Playing)));

        picker.CurrentId.ShouldBe("chrome");
    }

    [Fact]
    public void Pausing_keeps_the_current_session()
    {
        var picker = new SessionPicker();
        picker.Update(Snap(null, S("spotify", PlaybackStatus.Playing)));

        picker.Update(Snap(null, S("spotify", PlaybackStatus.Paused), S("chrome", PlaybackStatus.Paused)));

        picker.CurrentId.ShouldBe("spotify");
    }

    [Fact]
    public void A_manual_pick_holds_until_that_player_closes()
    {
        var picker = new SessionPicker();
        picker.Update(Snap(null, S("spotify", PlaybackStatus.Playing), S("chrome", PlaybackStatus.Paused)));
        picker.Pick("chrome");

        picker.Update(Snap(null, S("spotify", PlaybackStatus.Playing), S("chrome", PlaybackStatus.Paused), S("vlc", PlaybackStatus.Playing)));
        picker.CurrentId.ShouldBe("chrome");

        picker.Update(Snap(null, S("spotify", PlaybackStatus.Playing), S("vlc", PlaybackStatus.Playing)));
        picker.IsManual.ShouldBeFalse();
        picker.CurrentId.ShouldBe("vlc");
    }

    [Fact]
    public void Falls_back_to_windows_choice_then_the_first_session()
    {
        var picker = new SessionPicker();
        picker.Update(Snap("chrome", S("spotify", PlaybackStatus.Paused), S("chrome", PlaybackStatus.Paused)));
        picker.CurrentId.ShouldBe("chrome");

        var fresh = new SessionPicker();
        fresh.Update(Snap(null, S("spotify", PlaybackStatus.Paused)));
        fresh.CurrentId.ShouldBe("spotify");
    }

    [Fact]
    public void No_sessions_means_nothing_current()
    {
        var picker = new SessionPicker();
        picker.Update(Snap(null, S("spotify", PlaybackStatus.Playing)));

        picker.Update(MediaSnapshot.Empty).ShouldBeTrue();

        picker.CurrentId.ShouldBeNull();
    }
}
