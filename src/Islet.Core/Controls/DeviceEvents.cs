namespace Islet.Core.Controls;

public enum DeviceKind
{
    UsbStorage,
    Bluetooth,
}

/// <summary>CTL-12: a device the Controls mode lists. Battery is 0–100 when Windows reports it (CTL-20).</summary>
public sealed record DeviceEntry(string Id, DeviceKind Kind, string Name, bool Connected, int? Battery, Guid? Container = null);

/// <summary>
/// CTL-12: Windows lists a dual-mode headset twice (classic and LE endpoints). One row per kind and
/// name: connected if either is, the battery from whichever has it; connected devices first.
/// </summary>
public static class DeviceList
{
    public static IReadOnlyList<DeviceEntry> Merge(IEnumerable<DeviceEntry> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        return [.. devices
            .GroupBy(d => (d.Kind, Name: d.Name.Trim()), new KindNameComparer())
            .Select(g => g.First() with { Connected = g.Any(d => d.Connected), Battery = g.Select(d => d.Battery).FirstOrDefault(b => b is not null) })
            .OrderBy(d => d.Kind)
            .ThenByDescending(d => d.Connected)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private sealed class KindNameComparer : IEqualityComparer<(DeviceKind Kind, string Name)>
    {
        public bool Equals((DeviceKind Kind, string Name) x, (DeviceKind Kind, string Name) y) =>
            x.Kind == y.Kind && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((DeviceKind Kind, string Name) obj) => HashCode.Combine(obj.Kind, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
    }
}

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
