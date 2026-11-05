using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Shelf;
using Islet.Platform.Media;
using Islet.Platform.Shell;
using Microsoft.Extensions.Logging;

namespace Islet.App.Shelf;

/// <summary>
/// TLS-22: the file shelf. Files dropped on the island are kept by reference; they open with a
/// click and drag back out as files. Logs counts only, never names or paths. Calls run on the UI thread.
/// </summary>
public sealed class ShelfService(ShelfStore store, Tools.FfmpegService ffmpeg, TimeProvider time, ILogger<ShelfService> logger)
{
    private readonly Dictionary<string, ImageSource?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private List<ShelfItem>? _items;

    /// <summary>Raised after the shelf changes.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<ShelfItem> Items => _items ??= store.Load();

    /// <summary>True while one of the shelf's own drags is under way, so a drop back on the island is ignored.</summary>
    public bool Dragging { get; private set; }

    public static bool Exists(ShelfItem item) => File.Exists(item.Path) || Directory.Exists(item.Path);

    /// <summary>TLS-21: FFmpeg for audio and video, downloaded on request.</summary>
    public Tools.FfmpegService Ffmpeg => ffmpeg;

    /// <summary>An image (Magick) or an audio or video file (FFmpeg).</summary>
    public static bool CanConvert(ShelfItem item) =>
        File.Exists(item.Path) && (ImageConverter.CanConvert(item.Path) || Platform.Media.Ffmpeg.TargetsFor(item.Path).Any());

    public int Add(IReadOnlyCollection<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var count = store.Add(paths, time.GetUtcNow());
        _items = null;
        logger.LogInformation("Shelf: {Count} item(s) added", paths.Count);
        Changed?.Invoke(this, EventArgs.Empty);
        return count;
    }

    public void Remove(ShelfItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        store.Remove(item.Id);
        _items = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        store.Clear();
        _items = null;
        _thumbnails.Clear();
        logger.LogInformation("Shelf cleared");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Open(ShelfItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            logger.LogInformation("Shelf: an item didn't open ({Error})", ex.GetType().Name);
        }
    }

    /// <summary>
    /// TLS-21: converts an image off the UI thread; the new file is saved next to the original and
    /// put on the shelf. Returns its path, or null if Magick couldn't read or write it.
    /// </summary>
    public async Task<string?> ConvertAsync(ShelfItem item, ImageTarget target)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(target);
        var watch = Stopwatch.StartNew();
        try
        {
            var output = await Task.Run(() => ImageConverter.Convert(item.Path, target));
            logger.LogInformation("Shelf: an image converted to {Format} in {Ms} ms", target.Name, watch.ElapsedMilliseconds);
            Add([output]);
            return output;
        }
        catch (Exception ex) when (ex is ImageMagick.MagickException or IOException or UnauthorizedAccessException)
        {
            logger.LogInformation("Shelf: an image didn't convert to {Format} ({Error})", target.Name, ex.GetType().Name);
            return null;
        }
    }

    /// <summary>Converts audio or video with FFmpeg (installed first); the result goes on the shelf.</summary>
    public async Task<string?> ConvertMediaAsync(ShelfItem item, MediaTarget target, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(target);
        var watch = Stopwatch.StartNew();
        try
        {
            var output = await ffmpeg.ConvertAsync(item.Path, target, progress, CancellationToken.None);
            logger.LogInformation("Shelf: a media file {Result} to {Format} in {Ms} ms", output is null ? "didn't convert" : "converted", target.Name, watch.ElapsedMilliseconds);
            if (output is not null)
            {
                Add([output]);
            }

            return output;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            logger.LogInformation("Shelf: FFmpeg didn't run ({Error})", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>What a drag out carries: the file itself, as Explorer expects.</summary>
    public static DataObject DataFor(IEnumerable<ShelfItem> items) =>
        new(DataFormats.FileDrop, items.Select(i => i.Path).ToArray());

    /// <summary>Drags items out (Explorer, mail, chat); copy, move or link as the target chooses.</summary>
    public void DragOut(DependencyObject source, IReadOnlyList<ShelfItem> items)
    {
        Dragging = true;
        try
        {
            DragDrop.DoDragDrop(source, DataFor(items), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        finally
        {
            Dragging = false;
        }

        // A move leaves the shelf pointing at nothing: show it as gone.
        _thumbnails.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Explorer's thumbnail (or icon) for the item, cached; null when it's gone.</summary>
    public ImageSource? Thumbnail(ShelfItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_thumbnails.TryGetValue(item.Path, out var cached))
        {
            return cached;
        }

        ImageSource? image = null;
        if (Exists(item) && ShellImages.For(item.Path, 96, iconOnly: false) is { } pixels)
        {
            var bitmap = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null, pixels.Bgra, pixels.Stride);
            bitmap.Freeze();
            image = bitmap;
        }

        _thumbnails[item.Path] = image;
        return image;
    }
}
