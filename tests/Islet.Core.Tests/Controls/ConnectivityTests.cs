using Islet.Core.Controls;

namespace Islet.Core.Tests.Controls;

public sealed class ConnectivityTests
{
    private static NetworkState Wifi(NetworkLevel level = NetworkLevel.Online, string band = "5 GHz") => new(level, "HomeNet", true, 4, band);

    [Fact]
    public void Describes_wifi_ethernet_limited_and_offline()
    {
        Connectivity.Describe(Wifi()).ShouldBe("Wi-Fi · HomeNet · 5 GHz");
        Connectivity.Describe(new NetworkState(NetworkLevel.Online, "Network 2", false, null, null)).ShouldBe("Ethernet");
        Connectivity.Describe(Wifi(NetworkLevel.Limited)).ShouldBe("No internet · HomeNet");
        Connectivity.Describe(NetworkState.Offline).ShouldBe("Offline");
    }

    [Theory]
    [InlineData(6u, null, "2.4 GHz")]
    [InlineData(36u, null, "5 GHz")]
    [InlineData(37u, 6_135_000u, "6 GHz")]
    [InlineData(null, null, null)]
    public void Band_from_channel_or_frequency(uint? channel, uint? khz, string? band) =>
        Connectivity.BandFor(channel, khz).ShouldBe(band);

    [Fact]
    public void Only_real_level_changes_make_an_activity()
    {
        Connectivity.TransitionTitle(null, Wifi()).ShouldBeNull();
        Connectivity.TransitionTitle(Wifi(), Wifi(band: "2.4 GHz")).ShouldBeNull();
        Connectivity.TransitionTitle(Wifi(), NetworkState.Offline).ShouldBe("You're offline");
        Connectivity.TransitionTitle(NetworkState.Offline, Wifi()).ShouldBe("Back online");
        Connectivity.TransitionTitle(Wifi(), Wifi(NetworkLevel.Limited)).ShouldBe("Connected, no internet");
    }
}
