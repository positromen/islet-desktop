using System.Globalization;
using Islet.Core.Island;

namespace Islet.Core.Capture;

/// <summary>Captured pixels: 32-bit BGRA rows, top-down, physical pixels.</summary>
public sealed record CapturedImage(int Width, int Height, byte[] Bgra)
{
    public int Stride => Width * 4;

    /// <summary>The colour at (x, y) as #RRGGBB (tests and the colour picker).</summary>
    public string HexAt(int x, int y)
    {
        var i = (y * Stride) + (x * 4);
        return string.Create(CultureInfo.InvariantCulture, $"#{Bgra[i + 2]:X2}{Bgra[i + 1]:X2}{Bgra[i]:X2}");
    }

    /// <summary>A part of this image (a snip of a frozen screen).</summary>
    public CapturedImage Crop(PixelRect area)
    {
        var left = Math.Clamp(area.Left, 0, Width);
        var top = Math.Clamp(area.Top, 0, Height);
        var right = Math.Clamp(area.Right, left, Width);
        var bottom = Math.Clamp(area.Bottom, top, Height);
        var width = right - left;
        var height = bottom - top;
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Buffer.BlockCopy(Bgra, ((top + row) * Stride) + (left * 4), pixels, row * width * 4, width * 4);
        }

        return new CapturedImage(width, height, pixels);
    }
}

public enum CaptureKind
{
    Screen,
    Window,
    Region,
}

/// <summary>TLS-07: where screenshots go and what they're called.</summary>
public static class CaptureFiles
{
    /// <summary>Pictures\Islet.</summary>
    public static string Folder(string pictures) => Path.Combine(pictures, "Islet");

    /// <summary>"Islet 2026-11-04 14.30.05.png"; a second one in the same second gets " (2)".</summary>
    public static string NameFor(DateTimeOffset at, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);
        var stem = string.Create(CultureInfo.InvariantCulture, $"Islet {at.LocalDateTime:yyyy-MM-dd HH.mm.ss}");
        var name = stem + ".png";
        for (var n = 2; exists(name); n++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{stem} ({n}).png");
        }

        return name;
    }
}
