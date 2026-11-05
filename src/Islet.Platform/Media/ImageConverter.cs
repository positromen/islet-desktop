using System.Globalization;
using ImageMagick;

namespace Islet.Platform.Media;

/// <summary>A format the converter writes.</summary>
public sealed record ImageTarget(string Name, string Extension, MagickFormat Format);

/// <summary>
/// TLS-21: image conversion through Magick.NET (Apache 2.0). The result is written next to the
/// original with the new extension, never over an existing file. The first frame is converted
/// and turned upright (EXIF orientation); JPG gets a white background where the source was
/// transparent, and ICO is capped at 256 px, the format's limit.
/// </summary>
public static class ImageConverter
{
    public static IReadOnlyList<ImageTarget> Targets { get; } =
    [
        new("PNG", ".png", MagickFormat.Png),
        new("JPG", ".jpg", MagickFormat.Jpeg),
        new("WebP", ".webp", MagickFormat.WebP),
        new("AVIF", ".avif", MagickFormat.Avif),
        new("ICO", ".ico", MagickFormat.Ico),
    ];

    private static readonly HashSet<string> Readable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".jfif", ".webp", ".heic", ".heif", ".avif", ".bmp", ".gif", ".tif", ".tiff", ".ico",
    };

    public static bool CanConvert(string path) => Readable.Contains(Path.GetExtension(path));

    /// <summary>Converts <paramref name="source"/>; returns the new file's path.</summary>
    public static string Convert(string source, ImageTarget target, uint quality = 90)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentNullException.ThrowIfNull(target);
        using var image = new MagickImage(source);
        image.AutoOrient();
        if (target.Format == MagickFormat.Jpeg && image.HasAlpha)
        {
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaOption.Remove);
        }

        if (target.Format == MagickFormat.Ico && (image.Width > 256 || image.Height > 256))
        {
            image.Resize(new MagickGeometry(256, 256));
        }

        image.Quality = quality;
        var output = FreeName(Path.ChangeExtension(source, target.Extension));
        image.Write(output, target.Format);
        return output;
    }

    /// <summary>"photo.webp", or "photo (2).webp" if that's taken, and so on.</summary>
    public static string FreeName(string wanted)
    {
        ArgumentException.ThrowIfNullOrEmpty(wanted);
        if (!File.Exists(wanted) && !Directory.Exists(wanted))
        {
            return wanted;
        }

        var folder = Path.GetDirectoryName(wanted) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(wanted);
        var extension = Path.GetExtension(wanted);
        for (var n = 2; ; n++)
        {
            var candidate = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{stem} ({n}){extension}"));
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }
}
