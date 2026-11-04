namespace Islet.Core.SystemStatus;

/// <summary>SYS-08: one fixed drive.</summary>
public sealed record DriveUsage(string Name, string Label, long FreeBytes, long TotalBytes)
{
    public double UsedPercent => TotalBytes <= 0 ? 0 : 100.0 * (TotalBytes - FreeBytes) / TotalBytes;
}

/// <summary>
/// One reading of the whole system (SYS-01 to 05, 08, 09). Null means "not available on this PC"
/// (no GPU counters, no disk counters), never zero.
/// </summary>
public sealed record SystemSample(
    DateTimeOffset At,
    double CpuPercent,
    IReadOnlyList<double> CorePercents,
    double? GpuPercent,
    double MemoryPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    double UploadBytesPerSecond,
    double DownloadBytesPerSecond,
    double? DiskBusyPercent,
    double? DiskBytesPerSecond,
    IReadOnlyList<DriveUsage> Drives)
{
    /// <summary>SYS-11: GPU temperature in °C; null when there is none (see <see cref="GpuAsleep"/>).</summary>
    public double? GpuCelsius { get; init; }

    /// <summary>The NVIDIA GPU is asleep (hybrid laptop), so it isn't woken just to read it.</summary>
    public bool GpuAsleep { get; init; }

    /// <summary>The GPU's own fan in RPM, when its driver reports one (laptop fans usually belong to the embedded controller).</summary>
    public int? GpuFanRpm { get; init; }

    /// <summary>SYS-10: CPU temperature in °C, only while the optional Sensor Helper reports one.</summary>
    public double? CpuCelsius { get; init; }
}

/// <summary>SYS-16/17/18: the Status settings.</summary>
public sealed record StatusSettings
{
    public const double MinRefresh = 0.5;
    public const double MaxRefresh = 10;

    /// <summary>SYS-18: how often the open Status mode refreshes, in seconds; compact readings run slower.</summary>
    public double RefreshSeconds { get; set; } = 1;

    /// <summary>SYS-16: up to two metrics beside the collapsed pill ("cpu", "gpu", "ram", "net", "disk"). Empty = none, nothing sampled.</summary>
    public string? CompactFirst { get; set; }

    public string? CompactSecond { get; set; }

    /// <summary>SYS-17: high-use alerts.</summary>
    public bool Alerts { get; set; } = true;

    public StatusSettings Normalized() => this with
    {
        RefreshSeconds = Math.Clamp(RefreshSeconds, MinRefresh, MaxRefresh),
        CompactFirst = Metrics.IsKnown(CompactFirst) ? CompactFirst : null,
        CompactSecond = Metrics.IsKnown(CompactSecond) && CompactSecond != CompactFirst ? CompactSecond : null,
    };
}

/// <summary>The metrics the compact readings and alerts can name.</summary>
public static class Metrics
{
    public const string Cpu = "cpu";
    public const string Gpu = "gpu";
    public const string Ram = "ram";
    public const string Net = "net";
    public const string Disk = "disk";

    public static IReadOnlyList<string> All { get; } = [Cpu, Gpu, Ram, Net, Disk];

    public static bool IsKnown(string? id) => id is not null && All.Contains(id);

    /// <summary>"CPU 12%", "RAM 48%", "↓ 1.2 MB/s", "Disk 3%", or null when the PC doesn't report it.</summary>
    public static string? Compact(string id, SystemSample s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return id switch
        {
            Cpu => $"CPU {s.CpuPercent:0}%",
            Gpu => s.GpuPercent is { } g ? $"GPU {g:0}%" : null,
            Ram => $"RAM {s.MemoryPercent:0}%",
            Net => $"↓ {Rate(s.DownloadBytesPerSecond)}",
            Disk => s.DiskBusyPercent is { } d ? $"Disk {d:0}%" : null,
            _ => null,
        };
    }

    /// <summary>Bytes per second as "820 KB/s", "1.2 MB/s" (decimal units, as Task Manager shows them).</summary>
    public static string Rate(double bytesPerSecond) => bytesPerSecond switch
    {
        < 1_000 => $"{bytesPerSecond:0} B/s",
        < 1_000_000 => $"{bytesPerSecond / 1_000:0} KB/s",
        < 1_000_000_000 => $"{bytesPerSecond / 1_000_000:0.0} MB/s",
        _ => $"{bytesPerSecond / 1_000_000_000:0.0} GB/s",
    };

    /// <summary>"512 GB" style sizes for drives and memory (binary units, as Explorer shows them).</summary>
    public static string Size(long bytes) => bytes switch
    {
        < 1L << 30 => $"{bytes / (double)(1L << 20):0} MB",
        < 1L << 40 => $"{bytes / (double)(1L << 30):0.#} GB",
        _ => $"{bytes / (double)(1L << 40):0.##} TB",
    };
}
