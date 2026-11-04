using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Controls;
using Islet.Core.Pet;
using Islet.Core.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Activities;

public sealed class ActivityBannerTests
{
    [Theory]
    [InlineData(BannerKind.NowPlaying, true, 330, 46)]
    [InlineData(BannerKind.AgentFailed, true, 310, 38)]
    [InlineData(BannerKind.AgentDone, true, 300, 38)]
    [InlineData(BannerKind.Volume, false, 320, 42)]
    public void Banners_get_the_prototypes_pill_sizes(BannerKind kind, bool notch, double width, double height) =>
        ActivityBanner.PeekSize(kind, notch).ShouldBe((width, height));

    [Fact]
    public void Durations_read_like_the_prototype()
    {
        ActivityBanner.Duration(TimeSpan.FromSeconds(252)).ShouldBe("4m 12s");
        ActivityBanner.Duration(TimeSpan.FromSeconds(48)).ShouldBe("48s");
    }

    [Theory]
    [InlineData(BatteryAlertKind.PluggedIn, ActivityPriority.Normal, 40, true, "Charging", null)]
    [InlineData(BatteryAlertKind.Full, ActivityPriority.Normal, 100, true, "Fully charged", null)]
    [InlineData(BatteryAlertKind.Low, ActivityPriority.Normal, 15, false, "Low battery", "Plug in soon")]
    [InlineData(BatteryAlertKind.Low, ActivityPriority.High, 4, false, "Battery very low", "Plug in soon")]
    public void Battery_alerts_become_a_battery_row(BatteryAlertKind kind, ActivityPriority priority, int percent, bool charging, string name, string? detail)
    {
        var banner = BatteryAlerts.BannerFor(new BatteryAlert(kind, "t", "g", null, priority), new BatteryReading(percent, charging));
        (banner.Kind, banner.Name, banner.Detail, banner.Trailing, banner.Level, banner.Charging).ShouldBe((BannerKind.Battery, name, detail, $"{percent}%", percent / 100.0, charging));
    }

    [Fact]
    public void Volume_gets_a_bar_and_the_microphone_keeps_its_line()
    {
        var state = new EndpointState("Speakers", 0.6f, false, "Mic", false, default);
        var volume = VolumeOsd.BannerFor(new VolumeOsdItem(VolumeOsd.VolumeId, "Volume 60%", "g"), state)!;
        (volume.Kind, volume.Trailing).ShouldBe((BannerKind.Volume, "60"));
        volume.Level!.Value.ShouldBe(0.6, 1e-6);
        VolumeOsd.BannerFor(new VolumeOsdItem(VolumeOsd.VolumeId, "Muted", "g"), state with { Muted = true })!.Level.ShouldBe(0);
        VolumeOsd.BannerFor(new VolumeOsdItem(VolumeOsd.MicId, "Microphone off", "g"), state).ShouldBeNull();
    }

    [Fact]
    public void Agent_alerts_carry_the_done_and_failed_rows()
    {
        var policy = new AgentAlertPolicy(new FakeTimeProvider());
        var start = DateTimeOffset.Parse("2026-11-04T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var session = new AgentSession("s", "claude-code", @"C:\code\docs-site", AgentState.Working, "Editing", null, start, start, null, null, []);
        AgentEvent Event(string name, string? tool = null) => new("claude-code", "s", name, start.AddSeconds(252), null, tool, null, null, null, null, null, null, "boom", false, null, []);

        var done = policy.For(Event("Stop"), session, new AgentSettings())!.Banner!;
        (done.Kind, done.Name, done.Detail, done.Trailing).ShouldBe((BannerKind.AgentDone, "docs-site", "Done", "4m 12s"));
        var failed = policy.For(Event("PostToolUseFailure", "Bash"), session, new AgentSettings())!.Banner!;
        (failed.Kind, failed.Name, failed.Detail, failed.Trailing).ShouldBe((BannerKind.AgentFailed, "docs-site", "Bash failed", "Open"));
    }

    [Fact]
    public void Pausing_the_music_droops() =>
        (PetPoses.MusicPaused.Clip, PetPoses.MusicPaused.Moment).ShouldBe(("droop", "music-paused"));
}
