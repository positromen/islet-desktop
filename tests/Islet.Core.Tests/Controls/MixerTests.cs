using Islet.Core.Controls;

namespace Islet.Core.Tests.Controls;

public sealed class MixerTests
{
    private static AudioSessionInfo S(int pid, string name, float volume = 1, bool muted = false, bool playing = false, bool system = false) =>
        new(pid, name, null, volume, muted, playing, system);

    [Fact]
    public void Sessions_of_one_app_become_one_row()
    {
        var apps = Mixer.Group([S(10, "Firefox", 0.4f), S(11, "Firefox", 0.7f, playing: true), S(20, "Spotify", 0.5f)]);
        apps.Count.ShouldBe(2);
        var firefox = apps.Single(a => a.Name == "Firefox");
        firefox.ProcessIds.ShouldBe([10, 11]);
        firefox.Percent.ShouldBe(70);
        firefox.Playing.ShouldBeTrue();
    }

    [Fact]
    public void Playing_apps_come_first_and_system_sounds_last()
    {
        var apps = Mixer.Group([S(1, "Zoom"), S(2, "", system: true), S(3, "Spotify", playing: true), S(4, "Discord")]);
        apps.Select(a => a.Name).ShouldBe(["Spotify", "Discord", "Zoom", Mixer.SystemSoundsName]);
    }

    [Fact]
    public void An_app_is_muted_only_when_every_session_is()
    {
        Mixer.Group([S(1, "Chrome", muted: true), S(2, "Chrome", muted: false)])[0].Muted.ShouldBeFalse();
        Mixer.Group([S(1, "Chrome", muted: true), S(2, "Chrome", muted: true)])[0].Muted.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Teams call", "Microsoft Teams", "ms-teams", "Teams call")]
    [InlineData("@%SystemRoot%,-202", "Host", "svchost", "Host")]
    [InlineData(null, "Firefox", "firefox", "Firefox")]
    [InlineData(null, null, "vlc", "vlc")]
    [InlineData(null, null, null, "Unknown app")]
    public void Names_prefer_the_session_then_the_exe_description(string? display, string? description, string? process, string expected) =>
        Mixer.NameFor(display, description, process).ShouldBe(expected);
}
