using System.Management;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Devices.Display;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Gdi;
using Islet.Core.Controls;

namespace Islet.Platform.Displays;

/// <summary>
/// CTL-05: the built-in panel through WMI (WmiMonitorBrightness / WmiSetBrightness) and external
/// monitors through DDC/CI (dxva2). DDC/CI calls take tens of milliseconds, so callers run these
/// off the UI thread. Standard user; no elevation.
/// </summary>
public static class Brightness
{
    public const string BuiltInId = "builtin";
    private const string NoDdc = "This monitor doesn't accept brightness over DDC/CI. Turn on DDC/CI in its on-screen menu, or use its buttons.";

    public static IReadOnlyList<BrightnessTarget> Targets()
    {
        var result = new List<BrightnessTarget>();
        var builtIn = BuiltInLevel();
        if (builtIn is { } level)
        {
            result.Add(new BrightnessTarget(BuiltInId, "Built-in display", BuiltIn: true, level, Supported: true, null));
        }

        var skippedPanel = builtIn is null;
        var index = 0;
        foreach (var (monitor, name) in Monitors())
        {
            index++;
            var ddc = DdcLevel(monitor);
            if (ddc is { } percent)
            {
                result.Add(new BrightnessTarget($"ddc:{index}", name, BuiltIn: false, percent, Supported: true, null));
            }
            else if (!skippedPanel)
            {
                // The built-in panel never answers DDC/CI; WMI already covers it.
                skippedPanel = true;
            }
            else
            {
                result.Add(new BrightnessTarget($"ddc:{index}", name, BuiltIn: false, 0, Supported: false, NoDdc));
            }
        }

        return result;
    }

    /// <summary>Sets a target's brightness (0–100); false if the screen refused.</summary>
    public static bool Set(string id, int percent)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (id == BuiltInId)
        {
            return SetBuiltIn(percent);
        }

        if (!id.StartsWith("ddc:", StringComparison.Ordinal) || !int.TryParse(id.AsSpan(4), out var wanted))
        {
            return false;
        }

        var index = 0;
        foreach (var (monitor, _) in Monitors())
        {
            if (++index == wanted)
            {
                return SetDdc(monitor, percent);
            }
        }

        return false;
    }

    private static int? BuiltInLevel()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    return Convert.ToInt32(item["CurrentBrightness"], System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (COMException)
        {
        }

        return null;
    }

    private static bool SetBuiltIn(int percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject item in searcher.Get())
            {
                using (item)
                {
                    item.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Clamp(percent, 0, 100)]);
                    return true;
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (COMException)
        {
        }

        return false;
    }

    private static unsafe List<(HMONITOR Monitor, string Name)> Monitors()
    {
        var result = new List<(HMONITOR, string)>();
        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT?)null, (monitor, _, _, _) =>
        {
            var info = new MONITORINFOEXW();
            info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            var name = PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info) ? info.szDevice.ToString().Replace(@"\.\", string.Empty, StringComparison.Ordinal) : "Monitor";
            result.Add((monitor, name));
            return true;
        }, default);
        return result;
    }

    private static int? DdcLevel(HMONITOR monitor) => WithPhysical(monitor, handle =>
        PInvoke.GetMonitorBrightness(handle, out var min, out var current, out var max) != 0
            ? BrightnessScale.ToPercent(current, min, max)
            : (int?)null);

    private static bool SetDdc(HMONITOR monitor, int percent) => WithPhysical(monitor, handle =>
        PInvoke.GetMonitorBrightness(handle, out var min, out _, out var max) != 0
            && PInvoke.SetMonitorBrightness(handle, BrightnessScale.FromPercent(percent, min, max)) != 0);

    private static T? WithPhysical<T>(HMONITOR monitor, Func<SafeHandle, T?> action)
    {
        if (!PInvoke.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0)
        {
            return default;
        }

        var physical = new PHYSICAL_MONITOR[count];
        if (!PInvoke.GetPhysicalMonitorsFromHMONITOR(monitor, physical))
        {
            return default;
        }

        try
        {
            // The handle belongs to the PHYSICAL_MONITOR array, which DestroyPhysicalMonitors frees.
            using var handle = new Microsoft.Win32.SafeHandles.SafeFileHandle(physical[0].hPhysicalMonitor, ownsHandle: false);
            return action(handle);
        }
        finally
        {
            PInvoke.DestroyPhysicalMonitors(physical);
        }
    }
}
