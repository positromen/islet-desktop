using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Color;
using Islet.Core.Island;
using Islet.Platform.Appearance;
using Microsoft.Extensions.Logging;

namespace Islet.App.Themes;

/// <summary>
/// CUS-06 / ISL-15: the accent for one display from the owner's chosen source: lagoon, a custom
/// colour, the Windows accent, or that display's wallpaper (k-means in OKLab). Every dynamic
/// accent passes the 3:1 contrast guard against the island surface.
/// </summary>
public sealed class AccentResolver(ILogger<AccentResolver> logger)
{
    private readonly Dictionary<string, (DateTime Stamp, Rgb? Accent)> _wallpaperCache = [];

    public Color For(IslandSettings island, DisplayInfo display, Color surface)
    {
        ArgumentNullException.ThrowIfNull(island);
        ArgumentNullException.ThrowIfNull(display);
        var surfaceRgb = new Rgb(surface.R, surface.G, surface.B);
        Rgb? accent = island.Accent switch
        {
            AccentSource.Custom => ToRgb(IslandPalette.ParseColor(island.CustomAccent, IslandPalette.Lagoon)),
            AccentSource.Lagoon => ToRgb(IslandPalette.Lagoon),
            AccentSource.Windows => SystemColors.WindowsAccent() is { } w ? ColorExtractor.Guard(OkLab.From(w), surfaceRgb) : null,
            AccentSource.Wallpaper => FromWallpaper(display, surfaceRgb),
            _ => null,
        };
        return accent is { } a ? Color.FromRgb(a.R, a.G, a.B) : IslandPalette.Mono;
    }

    private Rgb? FromWallpaper(DisplayInfo display, Rgb surface)
    {
        var file = SystemColors.WallpaperFor(display.Bounds);
        if (file is null)
        {
            return null;
        }

        var stamp = File.GetLastWriteTimeUtc(file);
        var key = $"{file}|{surface.Hex}";
        if (_wallpaperCache.TryGetValue(key, out var cached) && cached.Stamp == stamp)
        {
            return cached.Accent;
        }

        Rgb? accent = null;
        try
        {
            accent = ColorExtractor.Accent(Downscale(file), surface);
            logger.LogInformation("Wallpaper accent for {Display}: {Accent}", display.DeviceName, accent?.Hex ?? "none (no strong colour)");
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException)
        {
            logger.LogWarning(ex, "Couldn't read the wallpaper for {Display}", display.DeviceName);
        }

        _wallpaperCache[key] = (stamp, accent);
        return accent;
    }

    /// <summary>Decodes the wallpaper straight to 32 px wide (cheap even for 4K files).</summary>
    private static List<Rgb> Downscale(string file)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(file);
        image.DecodePixelWidth = 32;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.EndInit();
        image.Freeze();

        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var stride = bgra.PixelWidth * 4;
        var bytes = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(bytes, stride, 0);
        var pixels = new List<Rgb>(bgra.PixelWidth * bgra.PixelHeight);
        for (var i = 0; i < bytes.Length; i += 4)
        {
            pixels.Add(new Rgb(bytes[i + 2], bytes[i + 1], bytes[i]));
        }

        return pixels;
    }

    private static Rgb ToRgb(Color c) => new(c.R, c.G, c.B);
}
