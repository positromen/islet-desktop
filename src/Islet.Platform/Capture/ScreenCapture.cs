using System.ComponentModel;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Dwm;
using global::Windows.Win32.Graphics.Gdi;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Islet.Core.Capture;
using Islet.Core.Island;

namespace Islet.Platform.Capture;

/// <summary>
/// TLS-07: screen pixels by GDI BitBlt from the desktop (CAPTUREBLT, so layered windows are
/// included). Islet is per-monitor DPI aware, so every rectangle is in physical pixels and a 150%
/// display captures at its full resolution. Runs only when the owner asks for a capture.
/// </summary>
public static class ScreenCapture
{
    private const uint CaptureBlt = 0x40000000;

    /// <summary>Any rectangle of the virtual screen, in physical pixels.</summary>
    public static unsafe CapturedImage Region(PixelRect area)
    {
        if (area.Width <= 0 || area.Height <= 0)
        {
            throw new ArgumentException("The capture area is empty.", nameof(area));
        }

        var screen = PInvoke.GetDC(HWND.Null);
        var memory = PInvoke.CreateCompatibleDC(screen);
        var bitmap = PInvoke.CreateCompatibleBitmap(screen, area.Width, area.Height);
        try
        {
            var old = PInvoke.SelectObject(memory, bitmap);
            if (!PInvoke.BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.Left, area.Top, ROP_CODE.SRCCOPY | (ROP_CODE)CaptureBlt))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "BitBlt failed");
            }

            PInvoke.SelectObject(memory, old);
            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = area.Width,
                    biHeight = -area.Height, // top-down rows
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0, // BI_RGB
                },
            };
            var pixels = new byte[area.Width * area.Height * 4];
            fixed (byte* data = pixels)
            {
                if (PInvoke.GetDIBits(memory, bitmap, 0, (uint)area.Height, data, &info, DIB_USAGE.DIB_RGB_COLORS) == 0)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetDIBits failed");
                }
            }

            // GDI leaves alpha at 0; screenshots are opaque.
            for (var i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 0xFF;
            }

            return new CapturedImage(area.Width, area.Height, pixels);
        }
        finally
        {
            PInvoke.DeleteObject(bitmap);
            PInvoke.DeleteDC(memory);
            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }

    /// <summary>The whole virtual screen (every monitor) and where it starts.</summary>
    public static (CapturedImage Image, PixelRect Bounds) AllScreens()
    {
        var bounds = VirtualScreen();
        return (Region(bounds), bounds);
    }

    public static PixelRect VirtualScreen()
    {
        var left = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        var top = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        return new PixelRect(left, top, left + PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN), top + PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));
    }

    /// <summary>
    /// A window's visible frame (DWM's extended frame bounds: no invisible resize borders or
    /// shadow), for a window capture. Null for a window that's gone or minimised.
    /// </summary>
    public static unsafe PixelRect? WindowBounds(nint hwnd)
    {
        var window = new HWND(hwnd);
        if (hwnd == 0 || PInvoke.IsIconic(window))
        {
            return null;
        }

        RECT frame;
        if (PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &frame, (uint)sizeof(RECT)).Failed
            && !PInvoke.GetWindowRect(window, out frame))
        {
            return null;
        }

        var rect = new PixelRect(frame.left, frame.top, frame.right, frame.bottom);
        return rect.Width > 0 && rect.Height > 0 ? rect : null;
    }

    /// <summary>The top-level window at a screen point (for "click a window" in the snipping overlay).</summary>
    public static unsafe nint TopLevelAt(int x, int y, nint skip = 0)
    {
        var hit = PInvoke.WindowFromPoint(new System.Drawing.Point(x, y));
        var root = PInvoke.GetAncestor(hit, GET_ANCESTOR_FLAGS.GA_ROOT);
        return root == new HWND(skip) ? 0 : (nint)root.Value;
    }
}
