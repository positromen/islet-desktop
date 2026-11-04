using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PetActivityReactionsTests
{
    [Theory]
    [InlineData("controls.headphones", "controls", "Headphones connected", "music", "headphones-on")]
    [InlineData("controls.headphones", "controls", "Headphones disconnected", "lookback", "headphones-off")]
    [InlineData("controls.usb", "usb", "SanDisk Ultra connected", "surprised", "usb-in")]
    [InlineData("controls.usb", "usb", "SanDisk Ultra removed", "tongue", "usb-out")]
    [InlineData("controls.network", "network", "You're offline", "scared", "offline")]
    [InlineData("controls.network", "network", "Back online", "victory", "online")]
    [InlineData("controls.network", "network", "Connected, no internet", "think", "no-internet")]
    [InlineData("status.alert.cpu", "status", "CPU at 95%", "sweat", "hot")]
    [InlineData("download", "test", "Download complete", "surprised", null)]
    public void Each_event_has_its_pose_and_line(string id, string source, string title, string clip, string? moment)
    {
        var reaction = PetActivityReactions.For(id, source, title)!.Value;
        (reaction.Clip, reaction.Moment).ShouldBe((clip, moment));
        if (moment is not null)
        {
            BubbleLines.Moments.ShouldContain(moment);
        }
    }

    [Theory]
    [InlineData("volume", "volume", "Volume 40%")]
    [InlineData("controls.brightness", "brightness", "Brightness 60%")]
    [InlineData("controls.battery", "battery", "Charging · 40%")]
    [InlineData("agent.alert.s", "agent", "Done")]
    public void Frequent_or_handled_elsewhere_events_get_nothing(string id, string source, string title) =>
        PetActivityReactions.For(id, source, title).ShouldBeNull();
}
