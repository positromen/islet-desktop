using System.Runtime.InteropServices;
using global::Windows.UI.ViewManagement;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Shell;
using Islet.Core.Color;
using Islet.Core.Island;
using Microsoft.Win32;

namespace Islet.Platform.Appearance;

/// <summary>CUS-06 / ISL-15 sources: the Windows accent colour and each display's wallpaper.</summary>
public static class SystemColors
{
    /// <summary>Windows accent (Settings > Personalisation > Colours), or null when unavailable.</summary>
    public static Rgb? WindowsAccent()
    {
        try
        {
            var c = new UISettings().GetColorValue(UIColorType.Accent);
            return new Rgb(c.R, c.G, c.B);
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// The wallpaper file on the display with these bounds (IDesktopWallpaper per monitor), falling
    /// back to the single wallpaper in the registry. Null for a solid colour or slideshow gap.
    /// </summary>
    public static unsafe string? WallpaperFor(PixelRect bounds)
    {
        try
        {
            var wallpaper = (IDesktopWallpaper)new DesktopWallpaper();
            try
            {
                wallpaper.GetMonitorDevicePathCount(out var count);
                for (uint i = 0; i < count; i++)
                {
                    PWSTR id;
                    wallpaper.GetMonitorDevicePathAt(i, &id);
                    try
                    {
                        RECT rect;
                        wallpaper.GetMonitorRECT(id, &rect);
                        if (rect.left != bounds.Left || rect.top != bounds.Top)
                        {
                            continue;
                        }

                        PWSTR path;
                        wallpaper.GetWallpaper(id, &path);
                        var file = path.ToString();
                        Marshal.FreeCoTaskMem((nint)path.Value);
                        if (!string.IsNullOrEmpty(file) && File.Exists(file))
                        {
                            return file;
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem((nint)id.Value);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(wallpaper);
            }
        }
        catch (COMException)
        {
            // Fall through to the registry.
        }

        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        return key?.GetValue("WallPaper") is string single && File.Exists(single) ? single : null;
    }
}
