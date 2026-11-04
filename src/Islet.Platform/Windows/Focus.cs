using global::Windows.Win32;
using global::Windows.Win32.Foundation;

namespace Islet.Platform.Windows;

/// <summary>Taking keyboard focus for the shortcut and handing it back afterwards.</summary>
public static class Focus
{
    public static nint Foreground() => PInvoke.GetForegroundWindow();

    /// <summary>Returns false when Windows refuses (focus-stealing rules); never throws.</summary>
    public static bool Give(nint hwnd) => hwnd != 0 && PInvoke.SetForegroundWindow(new HWND(hwnd));

    /// <summary>
    /// Brings one of our windows to the foreground after the owner clicked it to type. A plain
    /// SetForegroundWindow is often refused for a no-activate window, so on refusal this joins the
    /// foreground window's input queue for the call (the documented AttachThreadInput route) and
    /// tries again. No input is injected.
    /// </summary>
    public static bool Take(nint hwnd)
    {
        if (hwnd == 0)
        {
            return false;
        }

        var target = new HWND(hwnd);
        if (PInvoke.GetForegroundWindow() == target || PInvoke.SetForegroundWindow(target))
        {
            return true;
        }

        unsafe
        {
            var foreground = PInvoke.GetForegroundWindow();
            var theirs = foreground == HWND.Null ? 0u : PInvoke.GetWindowThreadProcessId(foreground, null);
            var ours = PInvoke.GetCurrentThreadId();
            var attached = theirs != 0 && theirs != ours && PInvoke.AttachThreadInput(theirs, ours, true);
            try
            {
                _ = PInvoke.BringWindowToTop(target);
                return PInvoke.SetForegroundWindow(target);
            }
            finally
            {
                if (attached)
                {
                    _ = PInvoke.AttachThreadInput(theirs, ours, false);
                }
            }
        }
    }
}
