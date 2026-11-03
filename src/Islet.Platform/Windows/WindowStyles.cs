using System.ComponentModel;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.Platform.Windows;

public static class WindowStyles
{
    /// <summary>
    /// Turns a window into an overlay that never takes focus and has no taskbar or Alt+Tab entry
    /// (WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW). <paramref name="clickThrough"/> also lets clicks pass
    /// through (WS_EX_TRANSPARENT; the window must be layered, i.e. AllowsTransparency in WPF).
    /// </summary>
    public static void MakeOverlay(nint hwnd, bool clickThrough)
    {
        var handle = new HWND(hwnd);
        var add = WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;
        if (clickThrough)
        {
            add |= WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_LAYERED;
        }

        Marshal.SetLastPInvokeError(0);
        var current = PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if (current == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetWindowLongPtr(GWL_EXSTYLE) failed");
        }

        Marshal.SetLastPInvokeError(0);
        var previous = PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, current | (nint)add);
        if (previous == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "SetWindowLongPtr(GWL_EXSTYLE) failed");
        }
    }

    /// <summary>Lets an overlay take focus (clears WS_EX_NOACTIVATE), e.g. so the owner can type a note.</summary>
    public static void AllowActivation(nint hwnd)
    {
        var handle = new HWND(hwnd);
        var current = PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        _ = PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, current & ~(nint)WINDOW_EX_STYLE.WS_EX_NOACTIVATE);
    }

    /// <summary>Small-icon size in physical pixels at the system DPI (tray icons).</summary>
    public static int SmallIconSize()
    {
        var size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        return size > 0 ? size : 16;
    }
}
