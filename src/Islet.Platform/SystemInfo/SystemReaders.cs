using System.Diagnostics;
using global::Windows.Win32;
using global::Windows.Win32.NetworkManagement.IpHelper;
using global::Windows.Win32.NetworkManagement.Ndis;
using global::Windows.Win32.System.Performance;
using global::Windows.Win32.System.SystemInformation;
using Islet.Core.SystemStatus;
using Islet.Platform.Audio;

namespace Islet.Platform.SystemInfo;

/// <summary>
/// SYS-01 to 05, 08, 09: one call reads the whole system. CPU from GetSystemTimes; per-core, GPU
/// and disk from one PDH query with wildcard counters; RAM from GlobalMemoryStatusEx; network
/// bytes from GetIfTable2 (physical interfaces that are up); drives from the fixed volumes. Not
/// thread safe: one sampler owns it and calls it from one thread at a time.
/// </summary>
public sealed class SystemReaders : IDisposable
{
    private const string CoresPath = @"\Processor Information(*)\% Processor Utility";
    private const string GpuPath = @"\GPU Engine(*)\Utilization Percentage";
    private const string DiskIdlePath = @"\PhysicalDisk(_Total)\% Idle Time";
    private const string DiskBytesPath = @"\PhysicalDisk(_Total)\Disk Bytes/sec";

    private readonly SystemLoad _cpu = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // PDH_FMT_NOCAP100: GPU engines can briefly read over 100.
    private const PDH_FMT Format = PDH_FMT.PDH_FMT_DOUBLE | (PDH_FMT)0x8000;

    private readonly PdhCloseQuerySafeHandle? _query;
    private readonly PDH_HCOUNTER _cores;
    private readonly PDH_HCOUNTER _gpu;
    private readonly PDH_HCOUNTER _diskIdle;
    private readonly PDH_HCOUNTER _diskBytes;
    private (ulong In, ulong Out, double At)? _lastNet;

    public SystemReaders()
    {
        if (PInvoke.PdhOpenQuery(null, 0, out var query) == 0)
        {
            _query = query;
            _cores = Add(CoresPath);
            _gpu = Add(GpuPath);
            _diskIdle = Add(DiskIdlePath);
            _diskBytes = Add(DiskBytesPath);
            _ = PInvoke.PdhCollectQueryData(Raw);
        }
    }

    /// <summary>One reading; the GPU temperature only when <paramref name="temperatures"/> (a view on screen shows it).</summary>
    public SystemSample Read(DateTimeOffset at, bool temperatures = false)
    {
        var cpu = _cpu.CpuPercent();
        if (_query is not null)
        {
            _ = PInvoke.PdhCollectQueryData(Raw);
        }

        var cores = GpuEngines.Cores(Array(_cores));
        var gpu = GpuEngines.Utilization(Array(_gpu));
        double? diskIdle = Array(_diskIdle) is [var idle, ..] ? idle.Value : null;
        double? diskBytes = Array(_diskBytes) is [var bytes, ..] ? bytes.Value : null;
        var (memoryPercent, used, total) = Memory();
        var (up, down) = Network();
        GpuTemperatureReading? heat = temperatures ? GpuTemperature.Read() : null;
        return new SystemSample(
            at,
            cpu,
            cores,
            gpu,
            memoryPercent,
            used,
            total,
            up,
            down,
            diskIdle is { } i ? Math.Clamp(100 - i, 0, 100) : null,
            diskBytes,
            Drives())
        {
            GpuCelsius = heat?.Celsius,
            GpuAsleep = heat?.State == GpuTemperatureState.Asleep,
            GpuFanRpm = heat?.FanRpm,
        };
    }

    private PDH_HQUERY Raw => new(_query!.DangerousGetHandle());

    public void Dispose() => _query?.Dispose();

    private PDH_HCOUNTER Add(string path) => PInvoke.PdhAddEnglishCounter(_query!, path, 0, out var counter) == 0 ? counter : default;

    private static unsafe List<(string Instance, double Value)> Array(PDH_HCOUNTER counter)
    {
        var result = new List<(string, double)>();
        if (counter.Value == null)
        {
            return result;
        }

        uint size = 0;
        uint count = 0;
        _ = PInvoke.PdhGetFormattedCounterArray(counter, Format, ref size, out count, out _);
        if (size == 0)
        {
            return result;
        }

        var buffer = new byte[size];
        fixed (byte* p = buffer)
        {
            if (PInvoke.PdhGetFormattedCounterArray(counter, Format, ref size, out count, out *(PDH_FMT_COUNTERVALUE_ITEM_W*)p) != 0)
            {
                return result;
            }

            var items = (PDH_FMT_COUNTERVALUE_ITEM_W*)p;
            for (var i = 0; i < count; i++)
            {
                var item = items[i];
                if (item.FmtValue.CStatus == 0)
                {
                    result.Add((item.szName.ToString(), item.FmtValue.Anonymous.doubleValue));
                }
            }
        }

        return result;
    }

    private static (double Percent, long Used, long Total) Memory()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!PInvoke.GlobalMemoryStatusEx(ref status))
        {
            return (0, 0, 0);
        }

        var total = (long)status.ullTotalPhys;
        var used = total - (long)status.ullAvailPhys;
        return (total == 0 ? 0 : 100.0 * used / total, used, total);
    }

    private unsafe (double Up, double Down) Network()
    {
        MIB_IF_TABLE2* table;
        if (PInvoke.GetIfTable2(&table) != 0)
        {
            return (0, 0);
        }

        ulong received = 0;
        ulong sent = 0;
        try
        {
            var rows = table->Table.AsSpan((int)table->NumEntries);
            foreach (ref readonly var row in rows)
            {
                // Physical interfaces that are up; loopback, tunnels and filter drivers would double-count.
                if (row.OperStatus == IF_OPER_STATUS.IfOperStatusUp && row.InterfaceAndOperStatusFlags.HardwareInterface && !row.InterfaceAndOperStatusFlags.FilterInterface)
                {
                    received += row.InOctets;
                    sent += row.OutOctets;
                }
            }
        }
        finally
        {
            PInvoke.FreeMibTable(table);
        }

        var now = _clock.Elapsed.TotalSeconds;
        var rates = _lastNet is { } last ? (Rates.PerSecond(last.Out, sent, now - last.At), Rates.PerSecond(last.In, received, now - last.At)) : (0d, 0d);
        _lastNet = (received, sent, now);
        return rates;
    }

    private static List<DriveUsage> Drives()
    {
        var drives = new List<DriveUsage>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive is { DriveType: DriveType.Fixed, IsReady: true })
                {
                    drives.Add(new DriveUsage(drive.Name.TrimEnd('\\'), drive.VolumeLabel, drive.AvailableFreeSpace, drive.TotalSize));
                }
            }
            catch (IOException)
            {
                // A drive went away while being read.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return drives;
    }
}
