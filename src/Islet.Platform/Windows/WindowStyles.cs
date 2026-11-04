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

    /// <summary>
    /// Puts a topmost window back at the top of the topmost band without activating it. The Windows 11
    /// taskbar shares that band, so clicking it can cover a window that sits on top of it.
    /// </summary>
    public static void KeepTopmost(nint hwnd)
    {
        // HWND_TOPMOST is (HWND)-1.
        const SET_WINDOW_POS_FLAGS flags = SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE;
        _ = PInvoke.SetWindowPos(new HWND(hwnd), new HWND(-1), 0, 0, 0, 0, flags);
    }

    /// <summary>Topmost at exact physical bounds (an overlay that must line up with the real screen).</summary>
    public static void Place(nint hwnd, int x, int y, int width, int height) =>
        _ = PInvoke.SetWindowPos(new HWND(hwnd), new HWND(-1), x, y, width, height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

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
