using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Gdi;
using global::Windows.Win32.UI.Shell;
using Islet.Core.Capture;

namespace Islet.Platform.Shell;

/// <summary>
/// Explorer's own icons and thumbnails (IShellItemImageFactory) for a path or an Apps-folder item
/// ("shell:AppsFolder\&lt;id&gt;"): the launcher's app icons (TLS-23) and the shelf's previews (TLS-22).
/// </summary>
public static class ShellImages
{
    /// <summary>
    /// The item's image at about <paramref name="size"/> px, as premultiplied BGRA rows top-down, or
    /// null if the shell has none. <paramref name="iconOnly"/> skips file-content thumbnails.
    /// </summary>
    public static unsafe CapturedImage? For(string parsingName, int size, bool iconOnly)
    {
        ArgumentException.ThrowIfNullOrEmpty(parsingName);
        var id = typeof(IShellItemImageFactory).GUID;
        object item;
        fixed (char* name = parsingName)
        {
            if (PInvoke.SHCreateItemFromParsingName(name, null, &id, out item).Failed)
            {
                return null;
            }
        }

        var factory = (IShellItemImageFactory)item;
        HBITMAP bitmap;
        try
        {
            var flags = SIIGBF.SIIGBF_BIGGERSIZEOK | (iconOnly ? SIIGBF.SIIGBF_ICONONLY : SIIGBF.SIIGBF_RESIZETOFIT);
            factory.GetImage(new SIZE(size, size), flags, &bitmap);
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }

        try
        {
            return Read(bitmap);
        }
        finally
        {
            PInvoke.DeleteObject(bitmap);
        }
    }

    private static unsafe CapturedImage? Read(HBITMAP bitmap)
    {
        BITMAP header;
        if (PInvoke.GetObject(bitmap, sizeof(BITMAP), &header) == 0 || header.bmWidth <= 0 || header.bmHeight == 0)
        {
            return null;
        }

        var width = header.bmWidth;
        var height = Math.Abs(header.bmHeight);
        var info = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = width,
                biHeight = -height, // top-down rows
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
            },
        };
        var pixels = new byte[width * height * 4];
        var screen = PInvoke.GetDC(HWND.Null);
        try
        {
            fixed (byte* data = pixels)
            {
                if (PInvoke.GetDIBits(screen, bitmap, 0, (uint)height, data, &info, DIB_USAGE.DIB_RGB_COLORS) == 0)
                {
                    return null;
                }
            }
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }

        return new CapturedImage(width, height, pixels);
    }
}
