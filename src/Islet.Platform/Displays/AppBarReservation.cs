using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Shell;
using Islet.Core.Island;

namespace Islet.Platform.Displays;

/// <summary>
/// ISL-19: registers a window as an AppBar so Windows shrinks the work area by a strip on the
/// docked edge; maximized windows then stop below the island. Off unless the owner turns it on.
/// </summary>
public sealed class AppBarReservation : IDisposable
{
    private const uint AbmNew = 0;
    private const uint AbmRemove = 1;
    private const uint AbmQueryPos = 2;
    private const uint AbmSetPos = 3;
    private const uint CallbackMessage = PInvoke.WM_APP + 2;

    private readonly HWND _window;
    private bool _registered;

    public AppBarReservation(nint window) => _window = new HWND(window);

    public bool IsActive => _registered;

    /// <summary>Reserves <paramref name="thicknessPx"/> on <paramref name="edge"/> of <paramref name="display"/>.</summary>
    public bool Reserve(IslandEdge edge, PixelRect display, int thicknessPx)
    {
        var data = NewData();
        if (!_registered)
        {
            data.uCallbackMessage = CallbackMessage;
            _registered = PInvoke.SHAppBarMessage(AbmNew, ref data) != 0;
            if (!_registered)
            {
                return false;
            }
        }

        data = NewData();
        data.uEdge = edge switch
        {
            IslandEdge.Left => 0,
            IslandEdge.Right => 2,
            _ => 1,
        };
        data.rc = edge switch
        {
            IslandEdge.Left => new RECT(display.Left, display.Top, display.Left + thicknessPx, display.Bottom),
            IslandEdge.Right => new RECT(display.Right - thicknessPx, display.Top, display.Right, display.Bottom),
            _ => new RECT(display.Left, display.Top, display.Right, display.Top + thicknessPx),
        };

        // Windows may move the strip past other appbars (a top taskbar); keep the thickness.
        PInvoke.SHAppBarMessage(AbmQueryPos, ref data);
        switch (edge)
        {
            case IslandEdge.Left:
                data.rc.right = data.rc.left + thicknessPx;
                break;
            case IslandEdge.Right:
                data.rc.left = data.rc.right - thicknessPx;
                break;
            default:
                data.rc.bottom = data.rc.top + thicknessPx;
                break;
        }

        PInvoke.SHAppBarMessage(AbmSetPos, ref data);
        return true;
    }

    public void Release()
    {
        if (!_registered)
        {
            return;
        }

        var data = NewData();
        PInvoke.SHAppBarMessage(AbmRemove, ref data);
        _registered = false;
    }

    public void Dispose() => Release();

    private unsafe APPBARDATA NewData() => new() { cbSize = (uint)sizeof(APPBARDATA), hWnd = _window };
}
