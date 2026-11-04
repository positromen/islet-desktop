using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Activities;
using Islet.Core.Capture;
using Islet.Core.Island;
using Islet.Platform.Capture;
using Islet.Platform.Displays;
using Microsoft.Extensions.Logging;

namespace Islet.App.Capture;

/// <summary>
/// TLS-07: full screen (the monitor under the pointer), the active window, or a region; saved as PNG
/// to Pictures\Islet and put on the clipboard (so it also lands in clipboard history), with a
/// banner. Captures happen only when the owner asks for one.
/// </summary>
public sealed class CaptureService(IActivityEngine activities, TimeProvider time, ILogger<CaptureService> logger)
{
    public const string ActivityId = "capture.saved";

    public static string Folder => CaptureFiles.Folder(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));

    /// <summary>The monitor under the pointer.</summary>
    public string? Screen() => Displays.UnderCursor() is { } display ? Save(ScreenCapture.Region(display.Bounds), CaptureKind.Screen) : null;

    /// <summary>The active window (Islet's own windows don't count).</summary>
    public string? Window(nint hwnd)
    {
        if (ScreenCapture.WindowBounds(hwnd) is not { } bounds)
        {
            return null;
        }

        // Clip to the screens: a window half off-screen captures only its visible part.
        var screen = ScreenCapture.VirtualScreen();
        var visible = new PixelRect(Math.Max(bounds.Left, screen.Left), Math.Max(bounds.Top, screen.Top), Math.Min(bounds.Right, screen.Right), Math.Min(bounds.Bottom, screen.Bottom));
        return visible.Width > 0 && visible.Height > 0 ? Save(ScreenCapture.Region(visible), CaptureKind.Window) : null;
    }

    public string? Region(PixelRect area) => area.Width > 1 && area.Height > 1 ? Save(ScreenCapture.Region(area), CaptureKind.Region) : null;

    /// <summary>Saves, copies and announces an image (also used by the snipping overlay and the editor).</summary>
    public string? Save(CapturedImage image, CaptureKind kind)
    {
        ArgumentNullException.ThrowIfNull(image);
        var bitmap = ToBitmap(image);
        string path;
        try
        {
            Directory.CreateDirectory(Folder);
            path = Path.Combine(Folder, CaptureFiles.NameFor(time.GetUtcNow(), name => File.Exists(Path.Combine(Folder, name))));
            using (var file = File.Create(path))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                encoder.Save(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Screenshot couldn't be saved");
            activities.Post(new ActivityRequest(ActivityId, "capture", ActivityPriority.Normal, "Screenshot not saved", "The Pictures folder isn't writable", "", ActivityBanner.Red, TimeSpan.FromSeconds(3), CoalesceKey: ActivityId));
            return null;
        }

        var copied = Copy(bitmap);
        logger.LogInformation("Screenshot ({Kind}, {Width}×{Height}) saved{Copied}", kind, image.Width, image.Height, copied ? " and copied" : string.Empty);
        activities.Post(new ActivityRequest(ActivityId, "capture", ActivityPriority.Normal, "Screenshot saved", copied ? $"Copied · {Path.GetFileName(path)}" : Path.GetFileName(path), "", null, TimeSpan.FromSeconds(3), CoalesceKey: ActivityId));
        return path;
    }

    /// <summary>Opens Pictures\Islet with the file selected.</summary>
    public static void Reveal(string path) => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    public static BitmapSource ToBitmap(CapturedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Bgra, image.Stride);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Puts an image on the clipboard (the editor's Copy).</summary>
    public bool Copy(CapturedImage image) => Copy(ToBitmap(image));

    private bool Copy(BitmapSource bitmap)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                var data = new DataObject();
                data.SetImage(bitmap);
                var png = new MemoryStream();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                encoder.Save(png);
                data.SetData("PNG", png);
                Clipboard.SetDataObject(data, copy: true);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(30);
            }
        }

        logger.LogInformation("Screenshot not copied: the clipboard stayed busy");
        return false;
    }
}
