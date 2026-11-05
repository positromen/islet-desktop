using System.Runtime.InteropServices;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Shell;
using Islet.Core.Island;

namespace Islet.Platform.Shell;

/// <summary>A display as the wallpaper API knows it: its id, its place and its current picture.</summary>
public sealed record WallpaperMonitor(string Id, int Number, PixelRect Bounds, string? Current);

/// <summary>TLS-20: per-monitor wallpaper through IDesktopWallpaper (Windows' own Personalisation API).</summary>
public static class Wallpaper
{
    public static readonly IReadOnlySet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".jxr",
    };

    /// <summary>The attached displays, left to right as Windows numbers them, each with its wallpaper file (or null).</summary>
    public static unsafe List<WallpaperMonitor> Monitors()
    {
        var monitors = new List<WallpaperMonitor>();
        var api = (IDesktopWallpaper)new DesktopWallpaper();
        try
        {
            api.GetMonitorDevicePathCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                PWSTR id;
                api.GetMonitorDevicePathAt(i, &id);
                var name = id.ToString();
                try
                {
                    RECT rect;
                    try
                    {
                        api.GetMonitorRECT(id, &rect);
                    }
                    catch (COMException)
                    {
                        continue; // Listed but not attached (a remembered display).
                    }

                    PWSTR path;
                    api.GetWallpaper(id, &path);
                    var file = path.ToString();
                    Marshal.FreeCoTaskMem((nint)path.Value);
                    monitors.Add(new WallpaperMonitor(name, monitors.Count + 1, new PixelRect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top), string.IsNullOrEmpty(file) ? null : file));
                }
                finally
                {
                    Marshal.FreeCoTaskMem((nint)id.Value);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(api);
        }

        return [.. monitors.OrderBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).Select((m, n) => m with { Number = n + 1 })];
    }

    /// <summary>Sets <paramref name="image"/> on one display, or on all when <paramref name="monitorId"/> is null.</summary>
    public static unsafe bool Set(string? monitorId, string image)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        if (!File.Exists(image))
        {
            return false;
        }

        var api = (IDesktopWallpaper)new DesktopWallpaper();
        try
        {
            fixed (char* monitor = monitorId)
            fixed (char* file = image)
            {
                api.SetWallpaper(monitorId is null ? null : monitor, file);
            }

            return true;
        }
        catch (COMException)
        {
            return false;
        }
        finally
        {
            Marshal.ReleaseComObject(api);
        }
    }
}
