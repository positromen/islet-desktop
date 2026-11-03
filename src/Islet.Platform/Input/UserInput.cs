using global::Windows.Win32;
using global::Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Islet.Platform.Input;

/// <summary>
/// PET-16/28: how long since the last keyboard or mouse input (GetLastInputInfo), and where the
/// pointer is. Both are cheap reads, no hooks; nothing about which keys were pressed.
/// </summary>
public static class UserInput
{
    public static unsafe TimeSpan IdleFor()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        if (!PInvoke.GetLastInputInfo(ref info))
        {
            return TimeSpan.Zero;
        }

        // Both are 32-bit millisecond tick counts; unsigned subtraction survives the 49-day wrap.
        var idle = unchecked((uint)Environment.TickCount - info.dwTime);
        return TimeSpan.FromMilliseconds(idle);
    }

    /// <summary>The pointer in physical pixels (virtual-screen coordinates), or null if Windows won't say.</summary>
    public static (int X, int Y)? CursorPosition() =>
        PInvoke.GetCursorPos(out var point) ? (point.X, point.Y) : null;
}
