using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Shelf;
using Islet.Platform.Shell;
using Microsoft.Extensions.Logging;

namespace Islet.App.Shelf;

/// <summary>
/// TLS-22: the file shelf. Files dropped on the island are kept by reference; they open with a
/// click and drag back out as files. Logs counts only, never names or paths. Calls run on the UI thread.
/// </summary>
public sealed class ShelfService(ShelfStore store, TimeProvider time, ILogger<ShelfService> logger)
{
    private readonly Dictionary<string, ImageSource?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private List<ShelfItem>? _items;

    /// <summary>Raised after the shelf changes.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<ShelfItem> Items => _items ??= store.Load();

    /// <summary>True while one of the shelf's own drags is under way, so a drop back on the island is ignored.</summary>
    public bool Dragging { get; private set; }

    public static bool Exists(ShelfItem item) => File.Exists(item.Path) || Directory.Exists(item.Path);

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
