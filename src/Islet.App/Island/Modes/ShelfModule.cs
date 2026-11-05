using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Shelf;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Shelf;

namespace Islet.App.Island.Modes;

/// <summary>
/// TLS-22: the Shelf mode. Files dropped on the island wait here with Explorer's thumbnails; a
/// click opens one, a drag takes it out again, × removes it. Send to phone comes with M10 (PHN-03).
/// </summary>
public sealed class ShelfModule(ShelfService shelf) : IIslandModule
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

    public object CreateExpandedView() => new ShelfView(shelf);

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
    private readonly WrapPanel _tiles = new();
    private IslandPalette? _palette;
    private Point _dragStart;

    public ShelfView(ShelfService shelf)
    {
        _shelf = shelf;
        Margin = new Thickness(0, 10, 0, 0);
        LastChildFill = true;
        Loaded += (_, _) => _shelf.Changed += OnChanged;
        Unloaded += (_, _) => _shelf.Changed -= OnChanged;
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
        if (items.Count > 0)
        {
            var clear = Chip(p, "Clear", () => _shelf.Clear());
            DockPanel.SetDock(clear, Dock.Right);
            header.Children.Add(clear);
        }

        header.Children.Add(new TextBlock
        {
            Text = items.Count == 0 ? "Drop files on the island to keep them here." : "Click to open · drag out to use",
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
        tile.MouseEnter += (_, _) => remove.Opacity = 1;
        tile.MouseLeave += (_, _) => remove.Opacity = 0;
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
