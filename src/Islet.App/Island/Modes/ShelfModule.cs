using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Shelf;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Shelf;
using Islet.Platform.Media;

namespace Islet.App.Island.Modes;

/// <summary>
/// TLS-22: the Shelf mode. Files dropped on the island wait here with Explorer's thumbnails; a
/// click opens one, a drag takes it out again, × removes it, and an image converts to another
/// format (TLS-21). Send to phone comes with M10 (PHN-03).
/// </summary>
public sealed class ShelfModule(ShelfService shelf, Action<IReadOnlyList<string>> sendToPhone) : IIslandModule
{
    public string Id => "shelf";

    public string Title => "Shelf";

    public string Glyph => "";

    public int Order => 7;

    public double ExpandedHeight => 250;

    public string PeekSummary => shelf.Items.Count switch
    {
        0 => "Drop files on the island to keep them here",
        1 => "1 file on the shelf",
        var n => string.Create(CultureInfo.CurrentCulture, $"{n} files on the shelf"),
    };

    public object CreateExpandedView() => new ShelfView(shelf, sendToPhone);

    public void Activate()
    {
        // The view does its work while on screen.
    }

    public void Deactivate()
    {
        // Nothing runs while closed.
    }
}

public sealed class ShelfView : DockPanel, IPaletteAware
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");

    private readonly ShelfService _shelf;
    private readonly Action<IReadOnlyList<string>> _sendToPhone;
    private readonly WrapPanel _tiles = new();
    private IslandPalette? _palette;
    private Point _dragStart;
    private ShelfItem? _converting;
    private string? _status;

    public ShelfView(ShelfService shelf, Action<IReadOnlyList<string>> sendToPhone)
    {
        _shelf = shelf;
        _sendToPhone = sendToPhone;
        Margin = new Thickness(0, 10, 0, 0);
        LastChildFill = true;
        Loaded += (_, _) =>
        {
            _shelf.Changed += OnChanged;
            Shown = this;
        };
        Unloaded += (_, _) =>
        {
            _shelf.Changed -= OnChanged;
            if (Shown == this)
            {
                Shown = null;
            }
        };
    }

    /// <summary>The Shelf view on screen, if any (dev checks).</summary>
    public static ShelfView? Shown { get; private set; }

    /// <summary>Dev: opens the convert row for the newest item of this kind, as its button would.</summary>
    public void PromptConvert(Func<ShelfItem, bool> kind)
    {
        _converting = _shelf.Items.FirstOrDefault(i => ShelfService.CanConvert(i) && kind(i));
        _status = null;
        Build();
    }

    public void ApplyPalette(IslandPalette palette)
    {
        if (palette.SameLook(_palette))
        {
            return;
        }

        _palette = palette;
        Build();
    }

    private void OnChanged(object? sender, EventArgs e) => Build();

    private void Build()
    {
        if (_palette is not { } p)
        {
            return;
        }

        Children.Clear();
        _tiles.Children.Clear();
        var items = _shelf.Items;
        var header = new DockPanel { Margin = new Thickness(4, 0, 0, 8), LastChildFill = true };
        if (_converting is { } converting)
        {
            // TLS-21: the format chips replace the header until one is picked or Cancel.
            var cancel = Chip(p, "Cancel", () =>
            {
                _converting = null;
                Build();
            });
            DockPanel.SetDock(cancel, Dock.Right);
            header.Children.Add(cancel);
            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            var extension = System.IO.Path.GetExtension(converting.Path);
            var options = new List<(string Name, Action Act)>();
            string label;
            if (ImageConverter.CanConvert(converting.Path))
            {
                label = "Convert to";
                options.AddRange(ImageConverter.Targets
                    .Where(t => !string.Equals(t.Extension, extension, StringComparison.OrdinalIgnoreCase))
                    .Select(t => (t.Name, (Action)(() => _ = ConvertAsync(converting, t)))));
            }
            else if (!_shelf.Ffmpeg.Installed)
            {
                // Audio and video need FFmpeg, which is only downloaded when asked for here.
                label = string.Create(CultureInfo.CurrentCulture, $"Needs FFmpeg ({Ffmpeg.DownloadBytes / 1_000_000} MB, once)");
                options.Add(("Download", () => _ = DownloadFfmpegAsync()));
            }
            else
            {
                label = "Convert to";
                options.AddRange(Ffmpeg.TargetsFor(converting.Path)
                    .Where(t => !string.Equals(t.Extension, extension, StringComparison.OrdinalIgnoreCase))
                    .Select(t => (t.Name, (Action)(() => _ = ConvertMediaAsync(converting, t)))));
            }

            chips.Children.Add(new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            foreach (var (name, act) in options)
            {
                var chip = Chip(p, name, act);
                chip.Margin = new Thickness(0, 0, 4, 0);
                chips.Children.Add(chip);
            }

            header.Children.Add(chips);
        }
        else if (items.Count > 0)
        {
            var clear = Chip(p, "Clear", () => _shelf.Clear());
            DockPanel.SetDock(clear, Dock.Right);
            header.Children.Add(clear);

            // PHN-03: every file on the shelf (folders stay) goes into one Send session.
            var files = items.Where(i => System.IO.File.Exists(i.Path)).Select(i => i.Path).ToList();
            if (files.Count > 0)
            {
                var send = Chip(p, "Send to phone", () => _sendToPhone(files));
                send.Margin = new Thickness(0, 0, 6, 0);
                DockPanel.SetDock(send, Dock.Right);
                header.Children.Add(send);
            }
        }

        header.Children.Add(new TextBlock
        {
            Text = _converting is not null ? string.Empty : _status ?? (items.Count == 0 ? "Drop files on the island to keep them here." : "Click to open · drag out to use"),
            FontFamily = TextFont,
            FontSize = 12,
            Foreground = p.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
        });
        SetDock(header, Dock.Top);
        Children.Add(header);

        foreach (var item in items)
        {
            _tiles.Children.Add(Tile(p, item));
        }

        Children.Add(new ScrollViewer { Content = _tiles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
    }

    private Border Tile(IslandPalette p, ShelfItem item)
    {
        var exists = ShelfService.Exists(item);
        var content = new Grid();
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        FrameworkElement picture = _shelf.Thumbnail(item) is { } image
            ? new Image { Source = image, Width = 44, Height = 44, Stretch = Stretch.Uniform }
            : new TextBlock { Text = "", FontFamily = IslandFonts.Icons, FontSize = 28, Foreground = p.TextSecondary, Height = 44, TextAlignment = TextAlignment.Center };
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(picture);
        stack.Children.Add(new TextBlock
        {
            Text = exists ? item.Name : $"{item.Name} (gone)",
            FontFamily = TextFont,
            FontSize = 10.5,
            Foreground = p.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 70,
            Margin = new Thickness(0, 4, 0, 0),
        });
        content.Children.Add(stack);

        var remove = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Background = p.Raised,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -4, -4, 0),
            Cursor = Cursors.Hand,
            Opacity = 0,
            Child = new TextBlock { Text = "", FontFamily = IslandFonts.Icons, FontSize = 10, Foreground = p.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        System.Windows.Automation.AutomationProperties.SetName(remove, $"Remove {item.Name}");
        remove.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _shelf.Remove(item);
        };
        content.Children.Add(remove);
        Border? convert = null;
        if (exists && ShelfService.CanConvert(item))
        {
            convert = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = p.Raised,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(-4, -4, 0, 0),
                Cursor = Cursors.Hand,
                Opacity = 0,
                ToolTip = "Convert",
                Child = new TextBlock { Text = "\uE895", FontFamily = IslandFonts.Icons, FontSize = 11, Foreground = p.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            System.Windows.Automation.AutomationProperties.SetName(convert, $"Convert {item.Name}");
            convert.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _converting = item;
                _status = null;
                Build();
            };
            content.Children.Add(convert);
        }

        var tile = new Border
        {
            Width = 80,
            Height = 82,
            Margin = new Thickness(0, 0, 6, 6),
            Padding = new Thickness(6, 8, 6, 4),
            CornerRadius = new CornerRadius(14),
            Background = p.Raised,
            Opacity = exists ? 1 : 0.45,
            Cursor = Cursors.Hand,
            Child = content,
            ToolTip = item.Path,
        };
        System.Windows.Automation.AutomationProperties.SetName(tile, item.Name);
        tile.MouseEnter += (_, _) =>
        {
            remove.Opacity = 1;
            convert?.Opacity = 1;
        };
        tile.MouseLeave += (_, _) =>
        {
            remove.Opacity = 0;
            convert?.Opacity = 0;
        };
        tile.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true; // Not a click on the island itself.
            _dragStart = e.GetPosition(this);
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (exists && (e.GetPosition(this) - _dragStart).Length <= 6)
            {
                _shelf.Open(item);
            }
        };
        tile.MouseMove += (_, e) =>
        {
            if (exists && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - _dragStart).Length > 6)
            {
                _shelf.DragOut(tile, [item]);
            }
        };
        return tile;
    }

    /// <summary>For the dev self-test: converts the newest image on the shelf as a chip click would.</summary>
    public static async Task<string?> ConvertNewestAsync(ShelfService shelf, string format)
    {
        ArgumentNullException.ThrowIfNull(shelf);
        var item = shelf.Items.FirstOrDefault(i => ShelfService.Exists(i) && ImageConverter.CanConvert(i.Path));
        var target = ImageConverter.Targets.FirstOrDefault(t => string.Equals(t.Name, format, StringComparison.OrdinalIgnoreCase));
        return item is null || target is null ? null : await shelf.ConvertAsync(item, target);
    }

    private async Task ConvertAsync(ShelfItem item, ImageTarget target)
    {
        _converting = null;
        _status = $"Converting to {target.Name}…";
        Build();
        var output = await _shelf.ConvertAsync(item, target);
        _status = output is null ? "Couldn't convert that one" : $"Saved {System.IO.Path.GetFileName(output)} next to the original";
        Build();
    }

    private async Task DownloadFfmpegAsync()
    {
        var item = _converting;
        _converting = null;
        _status = "Downloading FFmpeg…";
        Build();
        var shown = -1;
        var ok = await _shelf.Ffmpeg.InstallAsync(
            new Progress<double>(f =>
            {
                var percent = (int)(f * 100);
                if (percent != shown)
                {
                    shown = percent;
                    _status = string.Create(CultureInfo.CurrentCulture, $"Downloading FFmpeg {percent}%");
                    Build();
                }
            }),
            CancellationToken.None);
        _status = ok ? "FFmpeg is ready" : "FFmpeg didn't download (offline, or it didn't match its checksum)";
        _converting = ok ? item : null;
        Build();
    }

    private async Task ConvertMediaAsync(ShelfItem item, MediaTarget target)
    {
        _converting = null;
        _status = $"Converting to {target.Name}…";
        Build();
        var shown = -1;
        var output = await _shelf.ConvertMediaAsync(
            item,
            target,
            new Progress<double>(f =>
            {
                var percent = (int)(f * 100);
                if (percent != shown)
                {
                    shown = percent;
                    _status = string.Create(CultureInfo.CurrentCulture, $"Converting to {target.Name} {percent}%");
                    Build();
                }
            }));
        _status = output is null ? "Couldn't convert that one" : $"Saved {System.IO.Path.GetFileName(output)} next to the original";
        Build();
    }

    private static Border Chip(IslandPalette p, string text, Action act)
    {
        var chip = new Border
        {
            Child = new TextBlock { Text = text, FontFamily = TextFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary },
            Background = p.Raised,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 3, 12, 3),
            Cursor = Cursors.Hand,
        };
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            act();
        };
        return chip;
    }
}
