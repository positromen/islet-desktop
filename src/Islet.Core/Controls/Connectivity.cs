namespace Islet.Core.Controls;

public enum NetworkLevel
{
    Offline,
    Limited,
    Online,
}

/// <summary>CTL-11/CTL-01: the connection the island shows. Band is "2.4 GHz", "5 GHz" or "6 GHz" when known.</summary>
public sealed record NetworkState(NetworkLevel Level, string? Name, bool IsWifi, int? SignalBars, string? Band)
{
    public static NetworkState Offline { get; } = new(NetworkLevel.Offline, null, false, null, null);
}

public enum RadioKind
{
    WiFi,
    Bluetooth,
}

/// <summary>CTL-01/02: a radio Islet can switch, or the reason it can't (then the button opens Windows settings).</summary>
public sealed record RadioInfo(RadioKind Kind, bool Present, bool On, bool CanToggle, string? Reason)
{
    public string SettingsUri => Kind == RadioKind.WiFi ? "ms-settings:network-wifi" : "ms-settings:bluetooth";
}

public static class Connectivity
{
    /// <summary>One line for the Controls mode: "Wi-Fi · HomeNet · 5 GHz", "Ethernet", "No internet · HomeNet", "Offline".</summary>
    public static string Describe(NetworkState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var what = state.IsWifi ? "Wi-Fi" : "Ethernet";
        return state.Level switch
        {
            NetworkLevel.Offline => "Offline",
            NetworkLevel.Limited => state.Name is null ? "No internet" : $"No internet · {state.Name}",
            _ => string.Join(" · ", new[] { what, state.IsWifi ? state.Name : null, state.Band }.Where(p => !string.IsNullOrEmpty(p))),
        };
    }

    /// <summary>The Wi-Fi band from the channel number (1–14 are 2.4 GHz; 6 GHz needs the frequency, so 5 GHz+ otherwise).</summary>
    public static string? BandFor(uint? channel, uint? frequencyKhz)
    {
        if (frequencyKhz is { } f and > 0)
        {
            return f >= 5_925_000 ? "6 GHz" : f >= 5_000_000 ? "5 GHz" : "2.4 GHz";
        }

        return channel switch
        {
            null or 0 => null,
            <= 14 => "2.4 GHz",
            _ => "5 GHz",
        };
    }

    /// <summary>Only real changes of level make an island activity: going offline, and coming back.</summary>
    public static string? TransitionTitle(NetworkState? before, NetworkState now)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (before is null || before.Level == now.Level)
        {
            return null;
        }

        return now.Level switch
        {
            NetworkLevel.Offline => "You're offline",
            NetworkLevel.Limited => "Connected, no internet",
            _ => before.Level == NetworkLevel.Offline || before.Level == NetworkLevel.Limited ? "Back online" : null,
        };
    }
}
