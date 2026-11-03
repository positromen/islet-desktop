using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Controls;
using Islet.Core.Settings;
using Islet.Platform.Devices;
using Microsoft.Extensions.Logging;

namespace Islet.App.Controls;

/// <summary>
/// CTL-12/19, ACT-07: the device list for the Controls mode, and an island activity when a USB
/// drive is plugged in or removed (once per device and direction, 1 s debounce).
/// </summary>
public sealed class DeviceControls(DeviceWatchers watchers, IActivityEngine activities, ISettingsService settings, TimeProvider time, ILogger<DeviceControls> logger) : IDisposable
{
    public const string ActivityId = Islet.Core.Pet.PetActivityReactions.UsbId;

    private readonly DeviceAlertGate _gate = new(time);
    private IReadOnlyDictionary<Guid, (string Name, int Level)> _batteries = new Dictionary<Guid, (string, int)>();

    /// <summary>Raised on the UI thread when the device list changes.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Devices with headset battery levels (CTL-20) from their hands-free PnP device. Windows keeps
    /// the last level after a headset disconnects, so, like Windows Settings, a level shows only
    /// while the device is connected.
    /// </summary>
    public IReadOnlyList<DeviceEntry> Devices => [.. DeviceList.Merge(
        watchers.Devices.Select(d => d.Battery is null && d.Container is { } c && _batteries.TryGetValue(c, out var b) ? d with { Battery = b.Level } : d))
        .Select(d => d.Connected || d.Kind == DeviceKind.UsbStorage ? d : d with { Battery = null })];

    /// <summary>Re-reads headset battery levels (slow: a device query); the Controls mode calls it when it opens.</summary>
    public async Task RefreshBatteriesAsync()
    {
        _batteries = await DeviceWatchers.BatteryByContainerAsync().ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Start()
    {
        watchers.Arrived += OnArrived;
        watchers.ListChanged += OnListChanged;
        watchers.Start();
        _ = LogBluetoothLaterAsync();
    }

    public void Dispose()
    {
        watchers.Arrived -= OnArrived;
        watchers.ListChanged -= OnListChanged;
        watchers.Dispose();
    }

    private void OnListChanged(object? sender, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() => Changed?.Invoke(this, EventArgs.Empty));

    private void OnArrived(object? sender, (DeviceEntry Device, bool Added) e) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (e.Device.Kind != DeviceKind.UsbStorage || !settings.Current.Controls.UsbAlerts || !_gate.Allow(e.Device.Name, e.Added))
        {
            return;
        }

        logger.LogInformation("USB drive {State}", e.Added ? "connected" : "removed");
        activities.Post(new ActivityRequest(
            ActivityId,
            "usb",
            ActivityPriority.Normal,
            DeviceAlertGate.Title(e.Device.Name, e.Added),
            e.Added ? "USB drive" : "Safe to unplug next time from the tray",
            "\uE88E",
            e.Added ? "#2FD3C0" : null,
            TimeSpan.FromSeconds(3),
            CoalesceKey: $"{ActivityId}.{e.Device.Name}"));
    });

    // CTL-20 spike: what Windows reports for paired Bluetooth devices, once the first enumeration settles.
    private async Task LogBluetoothLaterAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
        foreach (var device in watchers.Devices.Where(d => d.Kind == DeviceKind.Bluetooth))
        {
            logger.LogInformation("Bluetooth: {Connected}, battery {Battery}", device.Connected ? "connected" : "paired", device.Battery is { } b ? $"{b}%" : "not reported");
        }

        var batteries = await DeviceWatchers.BatteryByContainerAsync().ConfigureAwait(false);
        foreach (var (_, (name, level)) in batteries)
        {
            logger.LogInformation("Battery on a device: {Level}% ({Name})", level, name);
        }

        logger.LogInformation("Devices: {Usb} USB drives, {Bluetooth} paired Bluetooth devices", watchers.Devices.Count(d => d.Kind == DeviceKind.UsbStorage), watchers.Devices.Count(d => d.Kind == DeviceKind.Bluetooth));
    }
}
