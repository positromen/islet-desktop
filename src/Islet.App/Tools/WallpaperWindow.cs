using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.App.Themes;
using Islet.Platform.Shell;

namespace Islet.App.Tools;

/// <summary>
/// TLS-20: pick a wallpaper from a folder's thumbnails and set it on one display or all of them
/// (IDesktopWallpaper). Pictures is the default folder, or Windows' own wallpapers when Pictures
/// has none. Thumbnails load off the UI thread. Esc or a click away closes.
/// </summary>
public sealed class WallpaperWindow : Window
{
    private const int MaxImages = 240;
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static string? _lastFolder;

    private readonly IslandPalette _palette;
    private readonly WrapPanel _grid = new();
    private readonly StackPanel _displays = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 10) };
    private readonly TextBlock _status;
    private readonly TextBlock _folderLabel;
    private List<WallpaperMonitor> _monitors = [];
    private string? _target; // null: all displays
    private string _folder;
    private int _version;
    private bool _closing;
    private bool _picking;

    public WallpaperWindow(IslandPalette palette)
    {
        _palette = palette;
        _folder = _lastFolder ?? DefaultFolder();
        Title = "Islet wallpaper";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Width = 600;
        Height = 500;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        var title = new TextBlock { Text = "Wallpaper", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = palette.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        _folderLabel = new TextBlock { FontFamily = TextFont, FontSize = 12, Foreground = palette.TextSecondary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 8, 0) };
        var choose = Chip("Choose folder", false, ChooseFolder);
        var top = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(title, Dock.Left);
        DockPanel.SetDock(choose, Dock.Right);
        top.Children.Add(title);
        top.Children.Add(choose);
        top.Children.Add(_folderLabel);

        _status = new TextBlock { FontFamily = TextFont, FontSize = 12, Foreground = palette.TextSecondary, Margin = new Thickness(2, 8, 0, 0) };
        var layout = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_displays, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        layout.Children.Add(top);
        layout.Children.Add(_displays);
        layout.Children.Add(_status);
        layout.Children.Add(new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Content = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(16),
            BorderBrush = palette.Stroke,
            BorderThickness = new Thickness(1),
            Child = layout,
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CloseQuietly();
            }
        };
        Deactivated += (_, _) =>
        {
            if (!_picking)
            {
                CloseQuietly();
            }
        };
        Loaded += (_, _) =>
        {
            Activate();
            _ = LoadAsync();
        };
        _monitors = Wallpaper.Monitors();
        BuildDisplays();
    }

    public static WallpaperWindow? Shown { get; private set; }

    /// <summary>For dev checks: how many thumbnails are on screen.</summary>
    public int ThumbnailCount => _grid.Children.Count;

    public static void Toggle(IslandPalette palette)
    {
        if (Shown is { } open)
        {
            open.CloseQuietly();
            return;
        }

        var window = new WallpaperWindow(palette);
        var area = SystemParameters.WorkArea;
        window.Left = area.Left + ((area.Width - window.Width) / 2);
        window.Top = area.Top + 100;
        Shown = window;
        window.Closed += (_, _) => Shown = null;
        window.Show();
    }

    private static string DefaultFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return Images(pictures).Any() ? pictures : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web", "Wallpaper");
    }

    private static IEnumerable<string> Images(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(folder, "*", options).Where(f => Wallpaper.Extensions.Contains(Path.GetExtension(f))).Take(MaxImages);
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

    private void BuildDisplays()
    {
        _displays.Children.Clear();
        _displays.Children.Add(Chip("All displays", _target is null, () =>
        {
            _target = null;
            BuildDisplays();
        }));
        if (_monitors.Count < 2)
        {
            return;
        }

        foreach (var monitor in _monitors)
        {
            var id = monitor.Id;
            _displays.Children.Add(Chip(string.Create(CultureInfo.CurrentCulture, $"Display {monitor.Number}"), _target == id, () =>
            {
                _target = id;
                BuildDisplays();
            }));
        }
    }

    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = _folder, Title = "Choose a folder of pictures" };
        _picking = true;
        try
        {
            if (dialog.ShowDialog(this) == true)
            {
                _folder = dialog.FolderName;
                _lastFolder = _folder;
                _ = LoadAsync();
            }
        }
        finally
        {
            _picking = false;
            Activate();
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_version;
        _folderLabel.Text = _folder;
        _grid.Children.Clear();
        var files = await Task.Run(() => Images(_folder).ToList());
        if (version != _version)
        {
            return;
        }

        _status.Text = files.Count == 0 ? "No pictures in this folder." : "Click a picture to set it.";
        var current = new HashSet<string>(_monitors.Select(m => m.Current).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            var tile = new Border
            {
                Width = 128,
                Height = 80,
                Margin = new Thickness(0, 0, 8, 8),
                CornerRadius = new CornerRadius(10),
                Background = _palette.Raised,
                BorderBrush = current.Contains(file) ? new SolidColorBrush(_palette.Accent) : Brushes.Transparent,
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                ToolTip = Path.GetFileName(file),
                Tag = file,
                Child = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = image },
            };
            System.Windows.Automation.AutomationProperties.SetName(tile, Path.GetFileName(file));
            tile.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                Apply(file);
            };
            _grid.Children.Add(tile);
        }

        // Thumbnails come from the shell off the UI thread, a few at a time.
        for (var i = 0; i < files.Count; i++)
        {
            var pixels = await Task.Run(() => ShellImages.For(files[i], 160, iconOnly: false));
            if (version != _version || _closing)
            {
                return;
            }

            if (pixels is not null && _grid.Children[i] is Border { Child: Border { Child: Image image } })
            {
                var bitmap = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null, pixels.Bgra, pixels.Stride);
                bitmap.Freeze();
                image.Source = bitmap;
            }
        }
    }

    private void Apply(string file)
    {
        var ok = Wallpaper.Set(_target, file);
        var where = _target is null ? "all displays" : $"Display {_monitors.First(m => m.Id == _target).Number}";
        _status.Text = ok ? $"Set on {where}." : "Windows didn't take that picture.";
        Serilog.Log.Information("Wallpaper: {Result} on {Where}", ok ? "set" : "refused", _target is null ? "all displays" : "one display");
        _monitors = Wallpaper.Monitors();
        foreach (var tile in _grid.Children.OfType<Border>())
        {
            tile.BorderBrush = _monitors.Any(m => string.Equals(m.Current, tile.Tag as string, StringComparison.OrdinalIgnoreCase))
                ? new SolidColorBrush(_palette.Accent)
                : Brushes.Transparent;
        }
    }

    private Border Chip(string text, bool on, Action act)
    {
        var chip = new Border
        {
            Background = on ? new SolidColorBrush(_palette.Accent) : _palette.Raised,
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontFamily = TextFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = on ? _palette.OnAccent : _palette.TextPrimary },
        };
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            act();
        };
        return chip;
    }
}
