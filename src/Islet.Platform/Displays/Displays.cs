using System.ComponentModel;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Gdi;
using global::Windows.Win32.UI.HiDpi;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Islet.Core.Island;
using Microsoft.Win32;

namespace Islet.Platform.Displays;

/// <summary>Display enumeration and window placement in physical pixels (PerMonitorV2).</summary>
public static class Displays
{
    public static unsafe IReadOnlyList<DisplayInfo> All()
    {
        var result = new List<DisplayInfo>();
        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT?)null, (monitor, _, _, _) =>
        {
            if (Describe(monitor) is { } info)
            {
                result.Add(info);
            }

            return true;
        }, default);
        return result;
    }

    /// <summary>The display a window is mostly on.</summary>
    public static DisplayInfo? ForWindow(nint hwnd) =>
        Describe(PInvoke.MonitorFromWindow(new HWND(hwnd), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST));

    /// <summary>The display under the mouse pointer.</summary>
    public static DisplayInfo? UnderCursor() =>
        PInvoke.GetCursorPos(out var point)
            ? Describe(PInvoke.MonitorFromPoint(point, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST))
            : null;

    /// <summary>Moves a window to a physical-pixel position without resizing or activating it.</summary>
    public static void Move(nint hwnd, int x, int y)
    {
        var flags = SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER;
        if (!PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, x, y, 0, 0, flags))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "SetWindowPos failed");
        }
    }

    /// <summary>Windows "Choose your app mode": true when apps should be light.</summary>
    public static bool AppsUseLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
    }

    private static unsafe DisplayInfo? Describe(HMONITOR monitor)
    {
        var info = new MONITORINFOEXW();
        info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info))
        {
            return null;
        }

        var scale = 1.0;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded && dpiX > 0)
        {
            scale = dpiX / 96.0;
        }

        var m = info.monitorInfo;
        return new DisplayInfo(
            info.szDevice.ToString(),
            new PixelRect(m.rcMonitor.left, m.rcMonitor.top, m.rcMonitor.right, m.rcMonitor.bottom),
            new PixelRect(m.rcWork.left, m.rcWork.top, m.rcWork.right, m.rcWork.bottom),
            scale,
            (m.dwFlags & 1) != 0); // MONITORINFOF_PRIMARY
    }
}
