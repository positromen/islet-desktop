using System.Runtime.InteropServices;
using Islet.Core.Controls;
using Microsoft.Extensions.Logging;
using Windows.Devices.Enumeration;
using Windows.Devices.Portable;

namespace Islet.Platform.Devices;

/// <summary>
/// CTL-12/19/20: DeviceWatcher for removable storage (StorageDevice selector) and Bluetooth
/// association endpoints (classic and LE, with connected and paired state). Devices present at
/// start are listed but never announced. Events come on WinRT threads; consumers marshal.
/// The Bluetooth battery level is read from the endpoint's battery property when Windows has one.
/// </summary>
public sealed class DeviceWatchers(ILogger<DeviceWatchers> logger) : IDisposable
{
    private const string IsConnected = "System.Devices.Aep.IsConnected";
    private const string IsPaired = "System.Devices.Aep.IsPaired";
    private const string AepContainer = "System.Devices.Aep.ContainerId";
    private const string Container = "System.Devices.ContainerId";

    // DEVPKEY_Bluetooth_Battery-style level some drivers publish on the endpoint (spike, CTL-20).
    private const string Battery = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    private const string BluetoothAqs =
        "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\") AND System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True";

    private readonly Lock _gate = new();
    private readonly Dictionary<string, DeviceEntry> _devices = [];
    private DeviceWatcher? _usb;
    private DeviceWatcher? _bluetooth;
    private bool _usbReady;
    private bool _bluetoothReady;

    /// <summary>A device arrived (added = true) or left after the initial enumeration finished.</summary>
    public event EventHandler<(DeviceEntry Device, bool Added)>? Arrived;

    /// <summary>The device list changed (any kind).</summary>
    public event EventHandler? ListChanged;

    public IReadOnlyList<DeviceEntry> Devices
    {
        get
        {
            lock (_gate)
            {
                return [.. _devices.Values.OrderBy(d => d.Kind).ThenByDescending(d => d.Connected).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
            }
        }
    }

    public void Start()
    {
        try
        {
            _usb = DeviceInformation.CreateWatcher(StorageDevice.GetDeviceSelector());
            _usb.Added += (_, info) => Add(info.Id, DeviceKind.UsbStorage, info.Name, connected: true, battery: null, announce: _usbReady);
            _usb.Removed += (_, update) => Remove(update.Id, announce: _usbReady);
            _usb.EnumerationCompleted += (_, _) => _usbReady = true;
            _usb.Start();

            _bluetooth = DeviceInformation.CreateWatcher(BluetoothAqs, [IsConnected, IsPaired, Battery, AepContainer], DeviceInformationKind.AssociationEndpoint);
            _bluetooth.Added += (_, info) => Add(info.Id, DeviceKind.Bluetooth, info.Name, Flag(info.Properties, IsConnected), Level(info.Properties), announce: false, info.Properties.TryGetValue(AepContainer, out var c) && c is Guid g ? g : null);
            _bluetooth.Updated += (_, update) => UpdateBluetooth(update);
            _bluetooth.Removed += (_, update) => Remove(update.Id, announce: false);
            _bluetooth.EnumerationCompleted += (_, _) => _bluetoothReady = true;
            _bluetooth.Start();
            logger.LogInformation("Device watchers started");
        }
        catch (COMException ex)
        {
            logger.LogWarning(ex, "Device watchers couldn't start");
        }
    }

    /// <summary>
    /// CTL-20: battery levels Windows keeps on the PnP devices of a Bluetooth headset (the hands-free
    /// device carries it), keyed by container. One level per device; no left, right or case.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, (string Name, int Level)>> BatteryByContainerAsync()
    {
        var result = new Dictionary<Guid, (string, int)>();
        try
        {
            var all = await DeviceInformation.FindAllAsync("System.Devices.Present:=System.StructuredQueryType.Boolean#True", [Battery, Container], DeviceInformationKind.Device);
            foreach (var device in all)
            {
                if (Level(device.Properties) is { } level && device.Properties.TryGetValue(Container, out var c) && c is Guid container)
                {
                    result[container] = (device.Name, level);
                }
            }
        }
        catch (COMException)
        {
        }

        return result;
    }

    public void Dispose()
    {
        foreach (var watcher in new[] { _usb, _bluetooth })
        {
            if (watcher is { Status: DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted })
            {
                watcher.Stop();
            }
        }
    }

    private void Add(string id, DeviceKind kind, string name, bool connected, int? battery, bool announce, Guid? container = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var entry = new DeviceEntry(id, kind, name.Trim(), connected, battery, container);
        lock (_gate)
        {
            _devices[id] = entry;
        }

        ListChanged?.Invoke(this, EventArgs.Empty);
        if (announce)
        {
            Arrived?.Invoke(this, (entry, true));
        }
    }

    private void Remove(string id, bool announce)
    {
        DeviceEntry? entry;
        lock (_gate)
        {
            if (!_devices.Remove(id, out entry))
            {
                return;
            }
        }

        ListChanged?.Invoke(this, EventArgs.Empty);
        if (announce)
        {
            Arrived?.Invoke(this, (entry, false));
        }
    }

    private void UpdateBluetooth(DeviceInformationUpdate update)
    {
        DeviceEntry? changed = null;
        lock (_gate)
        {
            if (_devices.TryGetValue(update.Id, out var entry))
            {
                var connected = update.Properties.ContainsKey(IsConnected) ? Flag(update.Properties, IsConnected) : entry.Connected;
                var battery = Level(update.Properties) ?? entry.Battery;
                changed = entry with { Connected = connected, Battery = battery };
                _devices[update.Id] = changed;
                if (_bluetoothReady && connected != entry.Connected)
                {
                    logger.LogInformation("Bluetooth device {State}", connected ? "connected" : "disconnected");
                }
            }
        }

        if (changed is not null)
        {
            ListChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool Flag(IReadOnlyDictionary<string, object> properties, string key) =>
        properties.TryGetValue(key, out var value) && value is bool b && b;

    private static int? Level(IReadOnlyDictionary<string, object> properties) =>
        properties.TryGetValue(Battery, out var value) && value is byte or int or uint ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) : null;
}
