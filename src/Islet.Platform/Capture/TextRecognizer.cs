using System.Runtime.InteropServices.WindowsRuntime;
using Islet.Core.Capture;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Islet.Platform.Capture;

/// <summary>
/// TLS-05: Windows.Media.Ocr with the user profile's languages, on this PC (no cloud). Small
/// regions are enlarged first: Windows OCR reads screen-sized text much better at 2×.
/// </summary>
public static class TextRecognizer
{
    /// <summary>Whether any profile language has an OCR pack.</summary>
    public static bool Available => OcrEngine.TryCreateFromUserProfileLanguages() is not null;

    /// <summary>The text, line by line; empty when there is none; null when OCR isn't available.</summary>
    public static async Task<string?> ReadAsync(CapturedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (OcrEngine.TryCreateFromUserProfileLanguages() is not { } engine)
        {
            return null;
        }

        var source = image;
        var limit = (int)OcrEngine.MaxImageDimension;
        if (Math.Max(image.Width, image.Height) * 2 <= limit && image.Height < 600)
        {
            source = Enlarge(image);
        }
        else if (Math.Max(image.Width, image.Height) > limit)
        {
            return null; // Larger than Windows OCR reads (10,000 px); never the case for a screen region.
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(source.Bgra.AsBuffer(), BitmapPixelFormat.Bgra8, source.Width, source.Height, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
    }

    // 2× by pixel doubling (keeps glyph edges sharp, which OCR prefers to smoothing).
    private static CapturedImage Enlarge(CapturedImage image)
    {
        var width = image.Width * 2;
        var pixels = new byte[width * image.Height * 2 * 4];
        for (var y = 0; y < image.Height * 2; y++)
        {
            var from = (y / 2) * image.Stride;
            var to = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                Buffer.BlockCopy(image.Bgra, from + ((x / 2) * 4), pixels, to + (x * 4), 4);
            }
        }

        return new CapturedImage(width, image.Height * 2, pixels);
    }
}
