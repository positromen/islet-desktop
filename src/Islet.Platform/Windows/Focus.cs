using global::Windows.Win32;
using global::Windows.Win32.Foundation;

namespace Islet.Platform.Windows;

/// <summary>Taking keyboard focus for the shortcut and handing it back afterwards.</summary>
public static class Focus
{
    public static nint Foreground() => PInvoke.GetForegroundWindow();

    /// <summary>Returns false when Windows refuses (focus-stealing rules); never throws.</summary>
    public static bool Give(nint hwnd) => hwnd != 0 && PInvoke.SetForegroundWindow(new HWND(hwnd));
}
