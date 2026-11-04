using System.Diagnostics;
using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Controls;
using Islet.Core.Pet;
using Islet.Core.Settings;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging;

namespace Islet.App.Controls;

/// <summary>
/// CTL-08/09/10, ACT-05/06: battery state for the Controls mode and the island's battery alerts.
/// Event-driven (PowerManager); desktops without a battery see nothing. Battery saver has no
/// public toggle, so its button opens the Windows page (FEASIBILITY.md).
/// </summary>
public sealed class PowerControls(IActivityEngine activities, ISettingsService settings, ILogger<PowerControls> logger)
{
    public const string ActivityId = Islet.Core.Pet.PetActivityReactions.BatteryId;

    private readonly BatteryAlerts _alerts = new();

    /// <summary>Raised on the UI thread when the battery reading changes.</summary>
    public event EventHandler<BatteryReading?>? Changed;

    public BatteryReading? Battery { get; private set; }

    public static bool EnergySaverOn => PowerInfo.EnergySaverOn;

    public void Start()
    {
        SystemLoad.BatteryChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => OnReading(SystemLoad.Battery()));
        OnReading(SystemLoad.Battery());
    }

    /// <summary>CTL-10 fallback: Windows has no public battery saver toggle; open its settings page.</summary>
    public static void OpenBatterySaverSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:batterysaver") { UseShellExecute = true });

    /// <summary>Developer menu: pretend the battery reads this.</summary>
    public void Fake(BatteryReading reading) => OnReading(reading);

    private void OnReading(BatteryReading? reading)
    {
        Battery = reading;
        Changed?.Invoke(this, reading);
        if (reading is not { } now || _alerts.Next(now, settings.Current.Controls.Normalized().LowBatteryLevels) is not { } alert)
        {
            return;
        }

        logger.LogInformation("Battery alert {Kind} at {Percent}%", alert.Kind, now.Percent);
        activities.Post(new ActivityRequest(
            ActivityId,
            "battery",
            alert.Priority,
            alert.Title,
            alert.Kind == BatteryAlertKind.Low ? "Plug in soon" : null,
            alert.Glyph,
            alert.Glow,
            TimeSpan.FromSeconds(alert.Kind == BatteryAlertKind.Low ? 6 : 3),
            CoalesceKey: ActivityId,
            Banner: BatteryAlerts.BannerFor(alert, now)));
    }
}
