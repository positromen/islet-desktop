using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Capture;
using Islet.Platform.Capture;
using Microsoft.Extensions.Logging;

namespace Islet.App.Capture;

/// <summary>
/// TLS-05/06: the text in a region goes to the clipboard (a banner says how much, never what);
/// Lens copies the image and opens lens.google.com to paste it into. Islet uploads nothing itself.
/// </summary>
public sealed class OcrService(IActivityEngine activities, CaptureService capture, ILogger<OcrService> logger)
{
    public const string ActivityId = "capture.ocr";
    public static readonly Uri LensAddress = new("https://lens.google.com/");

    public async Task<string?> ReadAndCopyAsync(CapturedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var text = await TextRecognizer.ReadAsync(image);
        if (text is null)
        {
            Post("Text recognition isn't available", "Add a language with OCR in Windows Settings → Language", ActivityBanner.Amber);
            return null;
        }

        if (text.Trim().Length == 0)
        {
            Post("No text found", "Try a larger area", null);
            return text;
        }

        var lines = text.Split(Environment.NewLine).Length;
        if (!SetText(text))
        {
            Post("Text found but not copied", "The clipboard was busy", ActivityBanner.Amber);
            return text;
        }

        logger.LogInformation("OCR: {Lines} lines, {Chars} chars copied", lines, text.Length);
        Post("Text copied", string.Create(CultureInfo.CurrentCulture, $"{lines} line{(lines == 1 ? string.Empty : "s")} · {text.Length} characters"), ActivityBanner.Green);
        return text;
    }

    /// <summary>TLS-06: the image on the clipboard, lens.google.com open to paste it into.</summary>
    public void Lens(CapturedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        capture.Copy(image);
        Process.Start(new ProcessStartInfo(LensAddress.ToString()) { UseShellExecute = true });
        Post("Image copied for Google Lens", "Paste it there with Ctrl+V", null);
    }

    private void Post(string title, string subtitle, string? glow) =>
        activities.Post(new ActivityRequest(ActivityId, "capture", ActivityPriority.Normal, title, subtitle, "", glow, TimeSpan.FromSeconds(3), CoalesceKey: ActivityId));

    private static bool SetText(string text)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(30);
            }
        }

        return false;
    }
}
