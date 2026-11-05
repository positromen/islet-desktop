using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.App.Themes;
using Islet.Core.Clipboard;

namespace Islet.App.ClipHistory;

/// <summary>
/// TLS-02/04: Ctrl+Alt+V. A search box, type filters and the newest matches (pinned first). Type to
/// search, ↑↓ to move, Enter or a click puts the item back on the clipboard and returns focus to the
/// app you were in (so Ctrl+V pastes it), Delete removes, Ctrl+P pins, Esc or a click away closes.
/// Rows drag out into other apps as the real thing (text, image or files).
/// </summary>
public sealed class ClipboardWindow : Window
{
    private const int MaxRows = 60;
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly SolidColorBrush Raised = Frozen(0x16, 0x18, 0x1D);
    private static readonly SolidColorBrush Selected = Frozen(0x23, 0x26, 0x2D);
    private static readonly Dictionary<long, BitmapSource?> Thumbs = [];

    private readonly ClipboardService _service;
    private readonly LinkPreviewService? _previews;
    private readonly IslandPalette _palette;
    private readonly nint _returnTo;
    private readonly TextBox _search;
    private readonly StackPanel _filters = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 8) };
    private readonly StackPanel _rows = new();
    private readonly TextBlock _footer;
    private readonly Button _pause;
    private IReadOnlyList<ClipboardEntry> _shown = [];
    private ClipboardKind? _kind;
    private int _selected;
    private Point _dragStart;
    private bool _closing;

    public ClipboardWindow(ClipboardService service, IslandPalette palette, nint returnTo, LinkPreviewService? previews = null)
    {
        _service = service;
        _previews = previews;
        _palette = palette;
        _returnTo = returnTo;
        Title = "Islet clipboard";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Width = 440;
        Height = 500;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        _search = new TextBox
        {
            FontFamily = TextFont,
            FontSize = 14,
            Foreground = palette.TextPrimary,
            CaretBrush = palette.TextPrimary,
            Background = Raised,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 8, 12, 8),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _search.Template = RoundedBox(_search);
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search clipboard history");
        _search.TextChanged += (_, _) =>
        {
            _selected = 0;
            Refresh();
        };

        _footer = new TextBlock { FontFamily = TextFont, FontSize = 12, Foreground = palette.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
        _pause = FooterButton(string.Empty, () => _service.SetPaused(!_service.Paused));
        var clear = FooterButton("Clear", () =>
        {
            _service.Clear();
            Refresh();
        });
        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = true };
        DockPanel.SetDock(clear, Dock.Right);
        DockPanel.SetDock(_pause, Dock.Right);
        footer.Children.Add(clear);
        footer.Children.Add(_pause);
        footer.Children.Add(_footer);

        BuildFilters();
        var scroll = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        var layout = new DockPanel();
        DockPanel.SetDock(_search, Dock.Top);
        DockPanel.SetDock(_filters, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(_search);
        layout.Children.Add(_filters);
        layout.Children.Add(footer);
        layout.Children.Add(scroll);
        Content = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(16),
            BorderBrush = palette.Stroke,
            BorderThickness = new Thickness(1),
            Child = layout,
        };

        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => CloseQuietly();
        Loaded += (_, _) =>
        {
            Activate();
            _search.Focus();
        };
        _service.Changed += OnServiceChanged;
        Closed += (_, _) => _service.Changed -= OnServiceChanged;
        Refresh();
    }

    private void OnServiceChanged(object? sender, EventArgs e) => Refresh();

    private void BuildFilters()
    {
        _filters.Children.Clear();
        foreach (var (label, kind) in new (string, ClipboardKind?)[] { ("All", null), ("Text", ClipboardKind.Text), ("Links", ClipboardKind.Link), ("Images", ClipboardKind.Image), ("Files", ClipboardKind.Files) })
        {
            var on = _kind == kind;
            var chip = new Border
            {
                Height = 26,
                Padding = new Thickness(11, 0, 11, 0),
                Margin = new Thickness(0, 0, 4, 0),
                CornerRadius = new CornerRadius(13),
                Background = on ? new SolidColorBrush(_palette.Accent) : Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = on ? _palette.OnAccent : _palette.TextSecondary, VerticalAlignment = VerticalAlignment.Center },
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, $"Show {label.ToLowerInvariant()}");
            var value = kind;
            chip.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _kind = value;
                _selected = 0;
                BuildFilters();
                Refresh();
            };
            _filters.Children.Add(chip);
        }
    }

    private void Refresh()
    {
        _shown = _service.Search(_search.Text, _kind);
        _rows.Children.Clear();
        if (!_service.Enabled)
        {
            _rows.Children.Add(Empty("Clipboard history is off", "Turn it on in Settings → Clipboard."));
        }
        else if (_shown.Count == 0)
        {
            _rows.Children.Add(string.IsNullOrWhiteSpace(_search.Text) && _kind is null
                ? Empty("Nothing copied yet", "Copy text, a link, an image or files and they'll be here.")
                : Empty("No matches", "Try fewer words."));
        }

        _selected = Math.Clamp(_selected, 0, Math.Max(0, _shown.Count - 1));
        for (var i = 0; i < Math.Min(_shown.Count, MaxRows); i++)
        {
            _rows.Children.Add(Row(_shown[i], i));
        }

        var count = _service.Items.Count;
        _footer.Text = _service.Paused ? "Paused · copies aren't saved" : count == 1 ? "1 item" : $"{count} items";
        ((TextBlock)_pause.Content).Text = _service.Paused ? "Resume" : "Pause";
    }

    private Border Row(ClipboardEntry entry, int index)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FrameworkElement icon = entry.Kind == ClipboardKind.Image && Thumb(entry) is { } thumb
            ? new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = new ImageBrush(thumb) { Stretch = Stretch.UniformToFill } }
            : new TextBlock { Text = Glyph(entry.Kind), FontFamily = IslandFonts.Icons, FontSize = 18, Foreground = _palette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(icon);

        // TLS-26: a link shows its page's title and picture once hovered (fetched then, never before).
        ShownPreview? shown = null;
        if (entry.Kind == ClipboardKind.Link && _previews is not null && _previews.TryCached(entry.Content.Text!, out var cached))
        {
            shown = cached;
        }

        if (shown?.Image is { } picture)
        {
            icon = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } };
            grid.Children.RemoveAt(0);
            grid.Children.Insert(0, icon);
        }

        var text = new TextBlock
        {
            Text = shown is { Preview: var p } ? (p.Title is { } title ? (p.Site is { } site && !title.Contains(site, StringComparison.OrdinalIgnoreCase) ? $"{title} · {site}" : title) : p.Site ?? Preview(entry)) : Preview(entry),
            FontFamily = TextFont,
            FontSize = 13,
            Foreground = _palette.TextPrimary,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 38,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        meta.Children.Add(new TextBlock { Text = Ago(entry.At), FontFamily = TextFont, FontSize = 11.5, Foreground = _palette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Right });
        if (entry.Pinned)
        {
            meta.Children.Add(new TextBlock { Text = "", FontFamily = IslandFonts.Icons, FontSize = 12, Foreground = _palette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 0, 0) });
        }

        Grid.SetColumn(meta, 2);
        grid.Children.Add(meta);

        var row = new Border
        {
            Child = grid,
            Padding = new Thickness(6, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 2),
            CornerRadius = new CornerRadius(12),
            Background = index == _selected ? Selected : Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = entry.Kind == ClipboardKind.Files ? string.Join(Environment.NewLine, entry.Content.Files!) : null,
        };
        System.Windows.Automation.AutomationProperties.SetName(row, $"{entry.Content.Describe()}, {Ago(entry.At)}");
        if (entry.Kind == ClipboardKind.Link && _previews is not null && shown is null)
        {
            var link = entry.Content.Text!;
            row.ToolTip = link;
            if (_previews.Why(link) is { } why)
            {
                text.Text = $"{Preview(entry)} · no preview: {why}";
            }

            row.MouseEnter += (_, _) =>
            {
                // A pointer passing over isn't a hover: wait 0.4 s, then fetch if it's still there.
                var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                wait.Tick += async (_, _) =>
                {
                    wait.Stop();
                    if (!row.IsMouseOver || _closing || _previews.TryCached(link, out _))
                    {
                        return;
                    }

                    text.Text = $"{Preview(entry)} · loading preview…";
                    var found = await _previews.GetAsync(link);
                    if (_closing)
                    {
                        return;
                    }

                    if (found is not null)
                    {
                        Refresh();
                    }
                    else
                    {
                        text.Text = $"{Preview(entry)} · no preview: {_previews.Why(link) ?? "none found"}";
                    }
                };
                wait.Start();
            };
        }
        row.MouseLeftButtonDown += (_, e) => _dragStart = e.GetPosition(this);
        row.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Use(entry);
        };
        row.MouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - _dragStart).Length > 6 && ClipboardService.DataFor(entry) is { } data)
            {
                // TLS-04: the real thing goes with the drag; the window stays so more can follow.
                DragDrop.DoDragDrop(row, data, DragDropEffects.Copy);
            }
        };
        return row;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                CloseQuietly();
                break;
            case Key.Down:
                Move(+1);
                break;
            case Key.Up:
                Move(-1);
                break;
            case Key.Enter when _shown.Count > 0:
                Use(_shown[_selected]);
                break;
            case Key.Delete when _shown.Count > 0 && (_search.Text.Length == 0 || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)):
                _service.Delete(_shown[_selected].Id);
                break;
            case Key.P when Keyboard.Modifiers == ModifierKeys.Control && _shown.Count > 0:
                _service.SetPinned(_shown[_selected].Id, !_shown[_selected].Pinned);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Move(int by)
    {
        if (_shown.Count == 0)
        {
            return;
        }

        _selected = Math.Clamp(_selected + by, 0, Math.Min(_shown.Count, MaxRows) - 1);
        for (var i = 0; i < _rows.Children.Count; i++)
        {
            if (_rows.Children[i] is Border row && row.Child is Grid)
            {
                row.Background = i == _selected ? Selected : Brushes.Transparent;
                if (i == _selected)
                {
                    row.BringIntoView();
                }
            }
        }
    }

    // Back on the clipboard, then focus returns to where the owner was, ready for Ctrl+V.
    private void Use(ClipboardEntry entry)
    {
        if (_service.Restore(entry))
        {
            CloseQuietly();
            Islet.Platform.Windows.Focus.Give(_returnTo);
        }
    }

    // Any close (Esc, a second Ctrl+Alt+V, the settings button) deactivates the window on its way
    // out; that Deactivated must not try to close it again.
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }

    private void CloseQuietly()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        Close();
    }

    private Grid Empty(string title, string hint)
    {
        var panel = new Grid { Margin = new Thickness(0, 60, 0, 0) };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = title, FontFamily = TextFont, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = hint, FontFamily = TextFont, FontSize = 12.5, Foreground = _palette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
        panel.Children.Add(stack);
        return panel;
    }

    private Button FooterButton(string label, Action click)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary },
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Hand,
        };
        button.Template = RoundedButton();
        button.Click += (_, _) => click();
        return button;
    }

    private static ControlTemplate RoundedButton()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Raised);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        border.SetValue(Border.PaddingProperty, new Thickness(12, 4, 12, 4));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    // A rounded box with a "Search" hint while it's empty.
    private ControlTemplate RoundedBox(TextBox box)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, box.Background);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        var grid = new FrameworkElementFactory(typeof(Grid));
        var hint = new FrameworkElementFactory(typeof(TextBlock), "Hint");
        hint.SetValue(TextBlock.TextProperty, "Search");
        hint.SetValue(TextBlock.ForegroundProperty, _palette.TextSecondary);
        hint.SetValue(MarginProperty, new Thickness(box.Padding.Left + 2, 0, 0, 0));
        hint.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        hint.SetValue(IsHitTestVisibleProperty, false);
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(MarginProperty, box.Padding);
        host.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        grid.AppendChild(hint);
        grid.AppendChild(host);
        border.AppendChild(grid);
        var template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };
        var empty = new Trigger { Property = TextBox.TextProperty, Value = string.Empty };
        empty.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible, "Hint"));
        template.Triggers.Add(empty);
        hint.SetValue(VisibilityProperty, Visibility.Collapsed);
        return template;
    }

    private static string Preview(ClipboardEntry entry) => entry.Kind switch
    {
        ClipboardKind.Image => "Image",
        ClipboardKind.Files => entry.Content.Files!.Count == 1
            ? Path.GetFileName(entry.Content.Files[0].TrimEnd('\\'))
            : $"{Path.GetFileName(entry.Content.Files[0].TrimEnd('\\'))} and {entry.Content.Files.Count - 1} more",
        _ => string.Join(' ', entry.Content.Text!.Split((char[])['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
    };

    private static string Glyph(ClipboardKind kind) => kind switch
    {
        ClipboardKind.Link => "",
        ClipboardKind.Image => "",
        ClipboardKind.Files => "",
        _ => "",
    };

    private static string Ago(DateTimeOffset at)
    {
        var age = DateTimeOffset.UtcNow - at;
        return age.TotalMinutes < 1 ? "now"
            : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m"
            : age.TotalDays < 1 ? $"{(int)age.TotalHours}h"
            : age.TotalDays < 2 ? "Yesterday"
            : at.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
    }

    private static BitmapSource? Thumb(ClipboardEntry entry)
    {
        if (Thumbs.TryGetValue(entry.Id, out var cached))
        {
            return cached;
        }

        BitmapSource? image = null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = new MemoryStream(entry.Content.Png!);
            bitmap.DecodePixelHeight = 72;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            image = bitmap;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException)
        {
            // Unreadable image: the row shows the glyph.
        }

        // Bounded: a long session of screenshots shouldn't keep every thumbnail.
        if (Thumbs.Count > 300)
        {
            Thumbs.Clear();
        }

        Thumbs[entry.Id] = image;
        return image;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
