namespace Islet.Core.Controls;

public enum DeviceKind
{
    UsbStorage,
    Bluetooth,
}

/// <summary>CTL-12: a device the Controls mode lists. Battery is 0–100 when Windows reports it (CTL-20).</summary>
public sealed record DeviceEntry(string Id, DeviceKind Kind, string Name, bool Connected, int? Battery);

/// <summary>
/// CTL-19: one plugged-in drive raises several Windows events (the disk, its volumes, a portable
/// device). Alerts go out once per device name and direction within a second, so plugging in and
/// unplugging a flash drive give one activity each.
/// </summary>
public sealed class DeviceAlertGate(TimeProvider time)
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(1);

    private readonly Dictionary<(string Name, bool Added), DateTimeOffset> _last = [];

    public bool Allow(string name, bool added)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var now = time.GetUtcNow();
        var key = (name.Trim(), added);
        if (_last.TryGetValue(key, out var at) && now - at < Window)
        {
            return false;
        }

        _last[key] = now;
        return true;
    }

    /// <summary>"SanDisk Ultra connected" / "SanDisk Ultra removed" — the name Windows gives, trimmed.</summary>
    public static string Title(string name, bool added) => $"{name.Trim()} {(added ? "connected" : "removed")}";
}
