using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.App.Launcher;
using Islet.App.Themes;
using Islet.App.Tools;
using Islet.Core.Color;
using Islet.Core.Island;
using Islet.Core.Launcher;
using Islet.Core.Tools;

namespace Islet.App.Island.Modes;

/// <summary>What the Tools tiles start (App owns the overlays).</summary>
public sealed record ToolsActions(Action Snip, Action Ocr, Action Colour, Action Draw, Action Clipboard, Action KeepAwake, Func<bool> KeepingAwake, Action Close, Action Memo, Func<bool> MemoRecording, Action Memos, Action Wallpaper, Action Phone);

/// <summary>
/// TLS-13 to 16 and 23 to 25: the Tools mode. One box: an app or Settings page to open (Ctrl+Alt+L
/// opens it with the keyboard), a sum, a conversion ("5 km in mi", "100 usd in inr") or any text
/// for a QR code; the answer copies with a click. Tiles start the screen tools, and the last
/// picked colours copy in any format.
/// </summary>
public sealed class ToolsModule(ToolsActions actions, CurrencyService currency, ColorPickerService colours, LauncherService launcher) : IIslandModule
{
    public string Id => "tools";

    public string Title => "Tools";

    public string Glyph => "";

    public int Order => 6;

    // Room for two rows of tiles at the owner's narrowest island.
    public double ExpandedHeight => 310;

    public string PeekSummary => "Open apps, calculate, convert, snip, OCR";

    public object CreateExpandedView() => new ToolsView(actions, currency, colours, launcher);

    public void Activate()
    {
        // The view does its work while on screen.
    }

    public void Deactivate()
    {
        // Nothing runs while closed.
    }
}

public sealed class ToolsView : StackPanel, IPaletteAware
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    private readonly ToolsActions _actions;
    private readonly CurrencyService _currency;
    private readonly ColorPickerService _colours;
    private readonly LauncherService _launcher;
    private readonly TextBox _input = new();
    private readonly TextBlock _answer = new() { FontFamily = DisplayFont, FontSize = 20, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _note = new() { FontFamily = TextFont, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Border _copy = new();
    private readonly Image _qr = new() { Width = 96, Height = 96, Visibility = Visibility.Collapsed };
    private readonly WrapPanel _tiles = new();
    private readonly StackPanel _swatches = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
    private readonly StackPanel _results = new() { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Border _qrChip = new();
    private readonly DockPanel _answerRow = new() { Margin = new Thickness(4, 8, 0, 0), LastChildFill = true, MinHeight = 30 };
    private List<RankedEntry> _matches = [];
    private int _selected;
    private IslandPalette? _palette;
    private string? _result;
    private int _version;
    private Window? _focusWindow;
    private nint _returnTo;

    public ToolsView(ToolsActions actions, CurrencyService currency, ColorPickerService colours, LauncherService launcher)
    {
        _actions = actions;
        _currency = currency;
        _colours = colours;
        _launcher = launcher;
        _copy.Visibility = Visibility.Collapsed;
        _copy.Cursor = Cursors.Hand;
        _copy.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_result is { } text && ColorPickerService.Copy(text))
            {
                _note.Text = "Copied";
            }
        };
        _qrChip.Visibility = Visibility.Collapsed;
        _qrChip.Cursor = Cursors.Hand;
        _qrChip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            ShowQr();
        };
        DockPanel.SetDock(_copy, Dock.Right);
        DockPanel.SetDock(_qrChip, Dock.Right);
        DockPanel.SetDock(_qr, Dock.Right);
        _answerRow.Children.Add(_copy);
        _answerRow.Children.Add(_qrChip);
        _answerRow.Children.Add(_qr);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(_answer);
        line.Children.Add(_note);
        _answerRow.Children.Add(line);
        Margin = new Thickness(0, 10, 0, 0);
        _input.TextChanged += (_, _) => _ = UpdateAsync();

        // The island never takes focus from a click; the box asks for it so it can be typed in, and
        // hands it back to the app the owner was in on Esc or when the island closes.
        _input.PreviewMouseLeftButtonDown += (_, _) => TakeKeyboard();
        _input.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape:
                    GiveBackKeyboard(returnFocus: true, "Esc");
                    break;
                case Key.Down or Key.Up when _matches.Count > 0:
                    _selected = (_selected + (e.Key == Key.Down ? 1 : _matches.Count - 1)) % _matches.Count;
                    BuildResults();
                    e.Handled = true;
                    break;
                case Key.Enter when _matches.Count > 0:
                    Launch(_matches[_selected].Entry);
                    e.Handled = true;
                    break;
                case Key.Enter when _result is { } answer:
                    _note.Text = ColorPickerService.Copy(answer) ? "Copied" : _note.Text;
                    e.Handled = true;
                    break;
                default:
                    break;
            }
        };
        IsVisibleChanged += (_, e) =>
        {
            if (!(bool)e.NewValue)
            {
                GiveBackKeyboard(returnFocus: true, "hidden");
            }
        };
        System.Windows.Automation.AutomationProperties.SetName(_input, "Search apps, calculate or convert");
        Loaded += (_, _) =>
        {
            _colours.Changed += OnColours;
            Shown = this;
        };
        Unloaded += (_, _) =>
        {
            _colours.Changed -= OnColours;
            GiveBackKeyboard(returnFocus: true, "unloaded");
            if (Shown == this)
            {
                Shown = null;
            }
        };
    }

    /// <summary>The Tools view on screen, if any (the dev self-test).</summary>
    public static ToolsView? Shown { get; private set; }

    /// <summary>Ctrl+Alt+L: the box takes the keyboard, its old text selected so typing replaces it.</summary>
    public bool FocusForSearch()
    {
        _launcher.Opened();
        var taken = TakeKeyboard();
        _input.SelectAll();
        return taken;
    }

    /// <summary>For the dev self-test: types <paramref name="text"/> and returns the results' names.</summary>
    public IReadOnlyList<string> SearchFor(string text)
    {
        _input.Text = text;
        return [.. _matches.Select(m => m.Entry.Name)];
    }

    /// <summary>For the dev self-test: rebuilds as a palette change and the toggle tiles do; returns the box's children.</summary>
    public int RebuildForTest()
    {
        for (var i = 0; i < 3; i++)
        {
            Build();
            BuildTiles();
        }

        return Children.Count;
    }

    /// <summary>For the dev self-test: whether the box has the keyboard.</summary>
    public bool HasKeyboard => _input.IsKeyboardFocused && _focusWindow is { } w && Islet.Platform.Windows.Focus.Foreground() == new WindowInteropHelper(w).Handle;

    /// <summary>Gives the box the keyboard (a click on it, or the dev self-test).</summary>
    public bool TakeKeyboard()
    {
        if (Window.GetWindow(this) is not { } window)
        {
            return false;
        }

        // Ask Windows, not Window.IsActive: on this no-activate window WPF can think it's active
        // while another app has the keyboard, and the keys then go there.
        var hwnd = new WindowInteropHelper(window).Handle;
        var before = Islet.Platform.Windows.Focus.Foreground();
        if (before != hwnd)
        {
            Islet.Platform.Windows.WindowStyles.AllowActivation(hwnd);
            if (!Islet.Platform.Windows.Focus.Take(hwnd))
            {
                Serilog.Log.Warning("Tools box: Windows refused the keyboard");
                Islet.Platform.Windows.WindowStyles.MakeOverlay(hwnd, clickThrough: false);
                return false;
            }

            if (_focusWindow is null)
            {
                _returnTo = before;
                _focusWindow = window;
                window.Deactivated += OnDeactivated;
            }
        }

        _input.Focus();
        Keyboard.Focus(_input);
        var ours = Islet.Platform.Windows.Focus.Foreground() == hwnd;
        Serilog.Log.Debug("Tools box: keyboard {Result}", ours && _input.IsKeyboardFocused ? "taken" : ours ? "foreground, box not focused" : "not taken");
        return ours && _input.IsKeyboardFocused;
    }

    private void OnDeactivated(object? sender, EventArgs e) => GiveBackKeyboard(returnFocus: false, "another window took focus");

    // Back to a window that never takes focus from a click; optionally the previous app gets the keyboard again.
    private void GiveBackKeyboard(bool returnFocus, string why)
    {
        if (_focusWindow is not { } window)
        {
            return;
        }

        _focusWindow = null;
        Serilog.Log.Debug("Tools box: keyboard given back ({Why})", why);
        window.Deactivated -= OnDeactivated;
        var hwnd = new WindowInteropHelper(window).Handle;
        Islet.Platform.Windows.WindowStyles.MakeOverlay(hwnd, clickThrough: false);
        if (returnFocus && Islet.Platform.Windows.Focus.Foreground() == hwnd && _returnTo != 0)
        {
            _ = Islet.Platform.Windows.Focus.Give(_returnTo);
        }

        _returnTo = 0;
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

    private void OnColours(object? sender, EventArgs e) => BuildSwatches();

    private void Build()
    {
        if (_palette is not { } p)
        {
            return;
        }

        Children.Clear();
        _input.FontFamily = TextFont;
        _input.FontSize = 13.5;
        _input.Foreground = p.TextPrimary;
        _input.CaretBrush = p.TextPrimary;
        _input.Background = p.Raised;
        _input.BorderThickness = new Thickness(0);
        _input.Padding = new Thickness(12, 7, 12, 7);
        _input.Template = Box(p);
        Children.Add(_input);

        _answer.Foreground = p.TextPrimary;
        _note.Foreground = p.TextSecondary;
        _copy.Child = new TextBlock { Text = "Copy", FontFamily = TextFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = p.OnAccent, VerticalAlignment = VerticalAlignment.Center };
        _copy.Background = new SolidColorBrush(p.Accent);
        _copy.CornerRadius = new CornerRadius(13);
        _copy.Padding = new Thickness(12, 4, 12, 4);
        _qrChip.Child = new TextBlock { Text = "QR code", FontFamily = TextFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        _qrChip.Background = p.Raised;
        _qrChip.CornerRadius = new CornerRadius(13);
        _qrChip.Padding = new Thickness(12, 4, 12, 4);
        Children.Add(_answerRow);
        Children.Add(_results);

        _tiles.Margin = new Thickness(0, 10, 0, 0);
        Children.Add(_tiles);
        Children.Add(_swatches);
        BuildTiles();
        BuildSwatches();
    }

    // The tiles alone: a toggle (keep-awake, memo) relabels its tile without touching the box.
    private void BuildTiles()
    {
        if (_palette is not { } p)
        {
            return;
        }

        _tiles.Children.Clear();
        foreach (var (glyph, label, act) in new (string, string, Action)[]
        {
            ("", "Snip", _actions.Snip),
            ("", "OCR", _actions.Ocr),
            ("", "Colour", _actions.Colour),
            ("", "Draw", _actions.Draw),
            ("", "Clipboard", _actions.Clipboard),
            ("", _actions.KeepingAwake() ? "Awake on" : "Keep awake", _actions.KeepAwake),
            ("", "QR", ShowQr),
            ("\uE720", _actions.MemoRecording() ? "Stop memo" : "Memo", _actions.Memo),
            ("\uE768", "Memos", _actions.Memos),
            ("\uEB9F", "Wallpaper", _actions.Wallpaper),
            ("\uE772", "Phone", _actions.Phone),
        })
        {
            _tiles.Children.Add(Tile(p, glyph, label, act));
        }
    }

    private Border Tile(IslandPalette p, string glyph, string label, Action act)
    {
        var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = IslandFonts.Icons, FontSize = 16, Foreground = p.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
        content.Children.Add(new TextBlock { Text = label, FontFamily = TextFont, FontSize = 10.5, Foreground = p.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
        var tile = new Border { Width = 62, Height = 50, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(14), Background = p.Raised, Child = content, Cursor = Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(tile, label);
        tile.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            act();
            if (label is "Keep awake" or "Awake on")
            {
                BuildTiles();
            }
            else if (label is "Memo" or "Stop memo")
            {
                // Recording starts or stops asynchronously; relabel once it has.
                var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                later.Tick += (_, _) =>
                {
                    later.Stop();
                    BuildTiles();
                };
                later.Start();
            }
        };
        return tile;
    }

    // The last picked colours: a click copies HEX; the tooltip has every format.
    private void BuildSwatches()
    {
        _swatches.Children.Clear();
        foreach (var picked in _colours.History.Take(10))
        {
            var colour = picked.Color;
            var dot = new Border
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 6, 0),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromRgb(colour.R, colour.G, colour.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = string.Join(Environment.NewLine, ColorFormats.All(colour).Select(f => $"{f.Name}  {f.Text}")),
            };
            dot.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                ColorPickerService.Copy(ColorFormats.Hex(colour));
                _answer.Text = ColorFormats.Hex(colour);
                _note.Text = "Copied";
            };
            _swatches.Children.Add(dot);
        }
    }

    private async Task UpdateAsync()
    {
        var version = ++_version;
        var text = _input.Text.Trim();
        _qr.Visibility = Visibility.Collapsed;
        _note.Text = string.Empty;
        _result = null;
        _matches = text.Length == 0 || Calculator.LooksLikeMath(text) ? [] : _launcher.Search(text, max: 4); // Four rows fit the island.
        _selected = 0;
        BuildResults();
        if (text.Length == 0)
        {
            Show(null, null);
            return;
        }

        if (ConversionText.Parse(text) is { } query)
        {
            if (Units.Convert(query) is { } unit)
            {
                Show(Calculator.Format(unit.Value), unit.Unit);
                return;
            }

            if (CurrencyRates.IsCurrency(query.From) && CurrencyRates.IsCurrency(query.To))
            {
                _answer.Text = "…";
                var rates = await _currency.RatesAsync();
                if (version != _version)
                {
                    return;
                }

                if (rates?.Convert(query.Amount, query.From, query.To) is { } money)
                {
                    Show(money.ToString("N2", CultureInfo.CurrentCulture), $"{query.To.ToUpperInvariant()} · ECB {rates.Date.ToString("d MMM", CultureInfo.CurrentCulture)}");
                }
                else
                {
                    Show(null, rates is null ? "No rates yet (offline?)" : "Unknown currency");
                }

                return;
            }
        }

        if (Calculator.LooksLikeMath(text))
        {
            if (Calculator.TryEvaluate(text, out var value, out var error))
            {
                Show(Calculator.Format(value), null);
            }
            else
            {
                Show(null, error);
            }

            return;
        }

        Show(null, _matches.Count == 0 ? "No app by that name" : null);
    }

    // TLS-23: the matching apps replace the tiles; the selected one opens with Enter, any with a click.
    private void BuildResults()
    {
        _results.Children.Clear();
        var any = _matches.Count > 0;
        _results.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        _tiles.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        _swatches.Visibility = _tiles.Visibility;
        if (!any || _palette is not { } p)
        {
            return;
        }

        for (var i = 0; i < _matches.Count; i++)
        {
            var entry = _matches[i].Entry;
            var row = new DockPanel { LastChildFill = true };
            var kind = new TextBlock
            {
                Text = entry.Kind switch { AppKind.Packaged => "Store app", AppKind.Setting => "Settings", _ => "App" },
                FontFamily = TextFont,
                FontSize = 11,
                Foreground = p.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
            };
            DockPanel.SetDock(kind, Dock.Right);
            row.Children.Add(kind);
            FrameworkElement icon = _launcher.Icon(entry) is { } image
                ? new Image { Source = image, Width = 22, Height = 22 }
                : new TextBlock { Text = "\uE9E9", FontFamily = IslandFonts.Icons, FontSize = 17, Foreground = p.TextPrimary, Width = 22, TextAlignment = TextAlignment.Center };
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text = entry.Name, FontFamily = TextFont, FontSize = 13.5, Foreground = p.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var item = new Border
            {
                Child = row,
                Height = 36,
                Padding = new Thickness(10, 0, 10, 0),
                CornerRadius = new CornerRadius(12),
                Background = i == _selected ? p.Raised : Brushes.Transparent,
                Cursor = Cursors.Hand,
            };
            System.Windows.Automation.AutomationProperties.SetName(item, entry.Name);
            item.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                Launch(entry);
            };
            _results.Children.Add(item);
        }
    }

    // The started app takes the foreground, so the keyboard isn't handed back to the old one.
    private void Launch(AppEntry entry)
    {
        GiveBackKeyboard(returnFocus: false, "launched");
        if (_launcher.Launch(entry))
        {
            _input.Text = string.Empty;
            _actions.Close();
        }
        else
        {
            _note.Text = "Couldn't open that";
        }
    }

    private void Show(string? answer, string? note)
    {
        _result = answer;
        _answer.Text = answer ?? string.Empty;
        _note.Text = note ?? string.Empty;
        _copy.Visibility = answer is null ? Visibility.Collapsed : Visibility.Visible;
        _qrChip.Visibility = answer is null && _input.Text.Trim().Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // TLS-16: a QR of the box's text, or of the clipboard's when the box is empty; the PNG is copied.
    private void ShowQr()
    {
        var text = _input.Text.Trim();
        if (text.Length == 0 && Clipboard.ContainsText())
        {
            text = Clipboard.GetText().Trim();
        }

        if (QrCodes.Png(text) is not { } png)
        {
            Show(null, text.Length == 0 ? "Type something or copy text first" : "Too long for a QR code");
            return;
        }

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = new MemoryStream(png);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        RenderOptions.SetBitmapScalingMode(_qr, BitmapScalingMode.NearestNeighbor);
        _qr.Source = image;
        _qr.Visibility = Visibility.Visible;
        _answer.Text = string.Empty;
        var data = new DataObject();
        data.SetImage(image);
        Clipboard.SetDataObject(data, copy: true);
        _note.Text = "QR code copied";
        _copy.Visibility = Visibility.Collapsed;
    }

    private static ControlTemplate Box(IslandPalette p)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, p.Raised);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        var grid = new FrameworkElementFactory(typeof(Grid));
        var hint = new FrameworkElementFactory(typeof(TextBlock), "Hint");
        hint.SetValue(TextBlock.TextProperty, "Search apps, or 2+2, 5 km in mi, 100 usd in inr");
        hint.SetValue(TextBlock.ForegroundProperty, p.TextSecondary);
        hint.SetValue(MarginProperty, new Thickness(14, 0, 0, 0));
        hint.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        hint.SetValue(IsHitTestVisibleProperty, false);
        hint.SetValue(VisibilityProperty, Visibility.Collapsed);
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(MarginProperty, new Thickness(12, 7, 12, 7));
        grid.AppendChild(hint);
        grid.AppendChild(host);
        border.AppendChild(grid);
        var template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };
        var empty = new Trigger { Property = TextBox.TextProperty, Value = string.Empty };
        empty.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible, "Hint"));
        template.Triggers.Add(empty);
        return template;
    }
}
