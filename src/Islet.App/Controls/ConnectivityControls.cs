using System.Diagnostics;
using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Controls;
using Islet.Platform.Network;
using Islet.Platform.Radios;
using Microsoft.Extensions.Logging;

namespace Islet.App.Controls;

/// <summary>
/// CTL-01/02/03/11: network, Wi-Fi and Bluetooth for the Controls mode. Connectivity is event
/// driven; going offline and coming back are island activities. Radios switch through
/// Windows.Devices.Radios or open their settings page with the reason. Do Not Disturb is Islet's
/// own (ACT-14), which always works; Windows' notification setting has no public toggle.
/// </summary>
public sealed class ConnectivityControls(IActivityEngine activities, ILogger<ConnectivityControls> logger)
{
    public const string ActivityId = Islet.Core.Pet.PetActivityReactions.NetworkId;

    /// <summary>Raised on the UI thread when the connection changes.</summary>
    public event EventHandler<NetworkState>? Changed;

    public NetworkState Network { get; private set; } = NetworkState.Offline;

    public bool DoNotDisturb
    {
        get => activities.DoNotDisturb;
        set => activities.DoNotDisturb = value;
    }

    public void Start()
    {
        NetworkStatus.Changed += (_, _) => _ = RefreshAsync();
        _ = RefreshAsync(first: true);
        _ = LogRadiosAsync();
    }

    private async Task LogRadiosAsync()
    {
        foreach (var radio in await RadiosAsync().ConfigureAwait(false))
        {
            logger.LogInformation("Radio {Kind}: {State}{Reason}", radio.Kind, !radio.Present ? "none" : radio.On ? "on" : "off", radio.CanToggle ? ", switchable" : $" ({radio.Reason})");
        }
    }

    public static Task<IReadOnlyList<RadioInfo>> RadiosAsync() => RadioSwitches.ReadAsync();

    /// <summary>Switches a radio; when Windows refuses, opens its settings page instead. Returns whether it switched.</summary>
    public async Task<bool> SetRadioAsync(RadioInfo radio, bool on)
    {
        ArgumentNullException.ThrowIfNull(radio);
        if (radio.CanToggle && await RadioSwitches.SetAsync(radio.Kind, on).ConfigureAwait(true))
        {
            logger.LogInformation("{Radio} turned {State}", radio.Kind, on ? "on" : "off");
            return true;
        }

        OpenSettings(radio.SettingsUri);
        return false;
    }

    public static void OpenSettings(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();

    private async Task RefreshAsync(bool first = false)
    {
        // NetworkInformation can block for a moment; read it off the UI thread.
        var now = await Task.Run(NetworkStatus.Current).ConfigureAwait(false);
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var before = first ? null : Network;
            Network = now;
            if (first)
            {
                logger.LogInformation("Network: {State}", Connectivity.Describe(now));
            }

            Changed?.Invoke(this, now);
            if (Connectivity.TransitionTitle(before, now) is { } title)
            {
                logger.LogInformation("Network {Level}", now.Level);
                activities.Post(new ActivityRequest(
                    ActivityId,
                    "network",
                    now.Level == NetworkLevel.Online ? ActivityPriority.Low : ActivityPriority.Normal,
                    title,
                    now.Level == NetworkLevel.Offline ? null : Connectivity.Describe(now),
                    now.Level == NetworkLevel.Online ? "\uE701" : "\uEB5E",
                    now.Level == NetworkLevel.Online ? null : "#FFB020",
                    TimeSpan.FromSeconds(3),
                    CoalesceKey: ActivityId));
            }
        });
    }
}
