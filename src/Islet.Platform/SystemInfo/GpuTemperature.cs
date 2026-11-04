using System.Globalization;
using System.Runtime.InteropServices;

namespace Islet.Platform.SystemInfo;

/// <summary>Why there is no GPU temperature, or that there is one.</summary>
public enum GpuTemperatureState
{
    Reading,
    NoSensor,
    Asleep,
}

/// <summary>A GPU temperature reading (and its fan, when the GPU drives one), or the reason there isn't one.</summary>
public readonly record struct GpuTemperatureReading(GpuTemperatureState State, double? Celsius, int? FanRpm = null);

/// <summary>
/// SYS-11: GPU temperature from WDDM, the source Task Manager uses
/// (D3DKMTQueryAdapterInfo, ADAPTERPERFDATA). Any vendor, no admin, and no vendor DLL in the
/// process: NVML would add about 14 MB that can't be unloaded again.
/// - On hybrid laptops the discrete GPU sleeps (D3) when nothing uses it. Each adapter's PnP
///   device power state is read first through Configuration Manager, which doesn't touch the
///   device, and a sleeping adapter is never queried, so Islet doesn't wake it.
/// - The hottest adapter that reports a temperature wins (integrated GPUs usually report none).
/// </summary>
public static unsafe partial class GpuTemperature
{
    private const int TypeDeviceIds = 31; // KMTQAITYPE_PHYSICALADAPTERDEVICEIDS
    private const int TypeAdapterPerfData = 62; // KMTQAITYPE_ADAPTERPERFDATA
    private const uint MicrosoftVendor = 0x1414; // Basic Render Driver
    private const uint CrSuccess = 0;
    private const uint CmGetIdListFilterClass = 0x200;
    private const uint CmGetIdListFilterPresent = 0x100;
    private const uint DevPropTypeBinary = 0x1003;
    private const int PowerStateD0 = 1;
    private const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";

    // DEVPKEY_Device_PowerData {a45c254e-df1c-4efd-8020-67d146a850e0}, 32: a CM_POWER_DATA blob.
    private static readonly DevPropKey PowerData = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 32);

    public static GpuTemperatureReading Read()
    {
        var devices = DisplayDevices();
        double? hottest = null;
        int? fan = null;
        var asleep = false;
        foreach (var adapter in Adapters())
        {
            try
            {
                if (!DeviceIds(adapter, out var vendor, out var device) || vendor == MicrosoftVendor)
                {
                    continue;
                }

                // An adapter whose PnP device isn't in D0 is asleep: querying it could wake it.
                var key = string.Create(CultureInfo.InvariantCulture, $"VEN_{vendor:X4}&DEV_{device:X4}");
                if (devices.FirstOrDefault(d => d.Contains(key, StringComparison.OrdinalIgnoreCase)) is { } id && !IsAwake(id))
                {
                    asleep = true;
                    continue;
                }

                var (celsius, rpm) = Perf(adapter);
                if (celsius is { } c && c > (hottest ?? 0))
                {
                    hottest = c;
                    fan = rpm;
                }
            }
            finally
            {
                var close = new CloseAdapter { Adapter = adapter };
                _ = D3DKMTCloseAdapter(&close);
            }
        }

        return hottest is { } h ? new(GpuTemperatureState.Reading, h, fan)
            : asleep ? new(GpuTemperatureState.Asleep, null)
            : new(GpuTemperatureState.NoSensor, null);
    }

    /// <summary>True while the device is in D0. Reads the last power state Windows recorded; never wakes it.</summary>
    internal static bool IsAwake(string instanceId)
    {
        if (CM_Locate_DevNodeW(out var node, instanceId, 0) != CrSuccess)
        {
            return false;
        }

        var key = PowerData;
        var buffer = new byte[64];
        var size = (uint)buffer.Length;
        if (CM_Get_DevNode_PropertyW(node, ref key, out var type, buffer, ref size, 0) != CrSuccess || type != DevPropTypeBinary || size < 8)
        {
            return false;
        }

        // CM_POWER_DATA: PD_Size (DWORD), then PD_MostRecentPowerState (DEVICE_POWER_STATE: 1 = D0).
        return BitConverter.ToInt32(buffer, 4) == PowerStateD0;
    }

    /// <summary>Open adapter handles; the caller closes each one.</summary>
    private static List<uint> Adapters()
    {
        var enumerate = default(EnumAdapters2);
        if (D3DKMTEnumAdapters2(&enumerate) != 0 || enumerate.Count == 0)
        {
            return [];
        }

        var infos = new AdapterInfo[enumerate.Count];
        fixed (AdapterInfo* pointer = infos)
        {
            enumerate.Adapters = pointer;
            if (D3DKMTEnumAdapters2(&enumerate) != 0)
            {
                return [];
            }
        }

        return [.. infos.Take((int)enumerate.Count).Select(i => i.Adapter)];
    }

    private static bool DeviceIds(uint adapter, out uint vendor, out uint device)
    {
        var ids = default(QueryDeviceIds);
        var ok = Query(adapter, TypeDeviceIds, &ids, sizeof(QueryDeviceIds));
        vendor = ids.VendorId;
        device = ids.DeviceId;
        return ok;
    }

    private static (double? Celsius, int? FanRpm) Perf(uint adapter)
    {
        var perf = default(AdapterPerfData);
        if (!Query(adapter, TypeAdapterPerfData, &perf, sizeof(AdapterPerfData)))
        {
            return (null, null);
        }

        // Tenths of a degree; 0 means the adapter reports no temperature (or no fan).
        return (perf.Temperature is > 0 and < 1500 ? perf.Temperature / 10.0 : null, perf.FanRpm is > 0 and < 20000 ? (int)perf.FanRpm : null);
    }

    private static bool Query(uint adapter, int type, void* data, int size)
    {
        var query = new QueryAdapterInfo { Adapter = adapter, Type = type, PrivateDriverData = data, PrivateDriverDataSize = (uint)size };
        return D3DKMTQueryAdapterInfo(&query) == 0;
    }

    private static List<string> DisplayDevices()
    {
        const uint flags = CmGetIdListFilterClass | CmGetIdListFilterPresent;
        if (CM_Get_Device_ID_List_SizeW(out var length, DisplayClass, flags) != CrSuccess || length == 0)
        {
            return [];
        }

        var buffer = new char[length];
        return CM_Get_Device_ID_ListW(DisplayClass, buffer, length, flags) == CrSuccess
            ? [.. new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries)]
            : [];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey(Guid fmtid, uint pid)
    {
        public Guid Fmtid = fmtid;
        public uint Pid = pid;
    }

    // D3DKMT_ENUMADAPTERS2
    [StructLayout(LayoutKind.Sequential)]
    private struct EnumAdapters2
    {
        public uint Count;
        public AdapterInfo* Adapters;
    }

    // D3DKMT_ADAPTERINFO: handle, LUID, source count, BOOL (20 bytes).
    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterInfo
    {
        public uint Adapter;
        public uint LuidLow;
        public int LuidHigh;
        public uint Sources;
        public int PrecisePresentRegionsPreferred;
    }

    // D3DKMT_QUERYADAPTERINFO
    [StructLayout(LayoutKind.Sequential)]
    private struct QueryAdapterInfo
    {
        public uint Adapter;
        public int Type;
        public void* PrivateDriverData;
        public uint PrivateDriverDataSize;
    }

    // D3DKMT_QUERY_DEVICE_IDS: physical adapter index, then D3DKMT_DEVICE_IDS.
    [StructLayout(LayoutKind.Sequential)]
    private struct QueryDeviceIds
    {
        public uint PhysicalAdapterIndex;
        public uint VendorId;
        public uint DeviceId;
        public uint SubVendorId;
        public uint SubSystemId;
        public uint RevisionId;
        public uint BusType;
    }

    // D3DKMT_ADAPTER_PERFDATA (64 bytes; the 64-bit fields are 8-aligned).
    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterPerfData
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOc;
        public ulong MemoryBandwidth;
        public ulong PcieBandwidth;
        public uint FanRpm;
        public uint Power;
        public uint Temperature;
        public byte PowerStateOverride;
    }

    // D3DKMT_CLOSEADAPTER
    [StructLayout(LayoutKind.Sequential)]
    private struct CloseAdapter
    {
        public uint Adapter;
    }

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3DKMTEnumAdapters2(EnumAdapters2* enumerate);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3DKMTQueryAdapterInfo(QueryAdapterInfo* query);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3DKMTCloseAdapter(CloseAdapter* close);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint CM_Locate_DevNodeW(out uint node, string deviceId, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint CM_Get_DevNode_PropertyW(uint node, ref DevPropKey key, out uint type, [Out] byte[] buffer, ref uint size, uint flags);
}
