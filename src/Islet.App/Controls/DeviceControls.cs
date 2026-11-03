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

    /// <summary>Raised on the UI thread when the device list changes.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<DeviceEntry> Devices => watchers.Devices;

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
