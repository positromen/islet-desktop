using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Capture;
using Islet.Core.Activities;
using Islet.Core.Capture;
using Islet.Core.Color;
using Islet.Core.Island;
using Islet.Platform.Capture;
using Islet.Platform.Displays;
using Microsoft.Extensions.Logging;

namespace Islet.App.Tools;

/// <summary>
/// TLS-10/11: Ctrl+Alt+C. The screens freeze; a loupe follows the pointer with the 15×15 pixels
/// around it enlarged and the colour's HEX; a click picks it (HEX copied, a banner in that colour),
/// Esc or a right click cancels. The last picks are kept for the Tools mode, in every format.
/// </summary>
public sealed class ColorPickerService(IActivityEngine activities, ILogger<ColorPickerService> logger)
{
    public const string ActivityId = "tools.color";
    public const int HistorySize = 12;

    private readonly List<PickedColor> _history = [];
    private readonly List<ColorPickerOverlay> _overlays = [];

    /// <summary>Raised on the UI thread after a pick.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<PickedColor> History => _history;

    public bool Picking => _overlays.Count > 0;

    public void Start()
    {
        if (Picking)
        {
            return;
        }

        var (frozen, origin) = ScreenCapture.AllScreens();
        foreach (var display in Displays.All())
        {
            var overlay = new ColorPickerOverlay(this, frozen, origin, display);
            _overlays.Add(overlay);
            overlay.Show();
        }

        _overlays.FirstOrDefault(o => o.Display.IsPrimary)?.Activate();
    }

    /// <summary>The colour at a screen point right now (also the developer menu's way in).</summary>
    public Rgb PickAt(int x, int y)
    {
        var pixel = ScreenCapture.Region(new PixelRect(x, y, x + 1, y + 1));
        var colour = new Rgb(pixel.Bgra[2], pixel.Bgra[1], pixel.Bgra[0]);
        Picked(colour);
        return colour;
    }

    public void Picked(Rgb colour)
    {
        Close();
        _history.Insert(0, new PickedColor(colour, DateTimeOffset.UtcNow));
        if (_history.Count > HistorySize)
        {
            _history.RemoveAt(_history.Count - 1);
        }

        var hex = ColorFormats.Hex(colour);
        Copy(hex);
        logger.LogInformation("Colour picked and copied");
        activities.Post(new ActivityRequest(ActivityId, "tools", ActivityPriority.Normal, $"{hex} copied", ColorFormats.OklchText(colour), "", hex, TimeSpan.FromSeconds(3), CoalesceKey: ActivityId));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Cancel() => Close();

    /// <summary>Copies one form of a colour (the Tools mode's format buttons).</summary>
    public static bool Copy(string text)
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

    private void Close()
    {
        foreach (var overlay in _overlays.ToList())
        {
            overlay.CloseOverlay();
        }

        _overlays.Clear();
    }
}

/// <summary>One monitor's frozen copy with the loupe.</summary>
public sealed class ColorPickerOverlay : Window
{
    private const int Sample = 15;
    private const int Zoom = 8;
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");

    private readonly ColorPickerService _service;
    private readonly CapturedImage _frozen;
    private readonly PixelRect _origin;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, Cursor = Cursors.Cross };
    private readonly Image _zoomed = new() { Width = Sample * Zoom, Height = Sample * Zoom, Stretch = Stretch.Fill };
    private readonly Border _loupe;
    private readonly TextBlock _hex = new() { FontFamily = TextFont, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _swatch = new() { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 6, 0), BorderBrush = Brushes.White, BorderThickness = new Thickness(1) };
    private Rgb _current;
    private bool _closing;

    public ColorPickerOverlay(ColorPickerService service, CapturedImage frozen, PixelRect origin, DisplayInfo display)
    {
        _service = service;
        _frozen = frozen;
        _origin = origin;
        Display = display;
        Title = "Islet colour picker";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        RenderOptions.SetBitmapScalingMode(_zoomed, BitmapScalingMode.NearestNeighbor);

        var screen = new Image { Stretch = Stretch.Fill, Source = CaptureService.ToBitmap(frozen.Crop(Local(display.Bounds))) };
        RenderOptions.SetBitmapScalingMode(screen, BitmapScalingMode.NearestNeighbor);

        // The loupe: enlarged pixels, a centre square, the swatch and HEX.
        var centre = new Border { Width = Zoom + 2, Height = Zoom + 2, BorderBrush = Brushes.White, BorderThickness = new Thickness(1), IsHitTestVisible = false };
        var glass = new Grid { Width = Sample * Zoom, Height = Sample * Zoom, ClipToBounds = true };
        glass.Children.Add(_zoomed);
        glass.Children.Add(centre);
        var label = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        label.Children.Add(_swatch);
        label.Children.Add(_hex);
        var stack = new StackPanel();
        stack.Children.Add(new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = glass });
        stack.Children.Add(label);
        _loupe = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(6, 6, 6, 8),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = stack,
            IsHitTestVisible = false,
        };

        var root = new Grid();
        root.Children.Add(screen);
        root.Children.Add(_canvas);
        _canvas.Children.Add(_loupe);
        Content = root;

        SourceInitialized += (_, _) => Islet.Platform.Windows.WindowStyles.Place(new WindowInteropHelper(this).Handle, display.Bounds.Left, display.Bounds.Top, display.Bounds.Width, display.Bounds.Height);
        _canvas.MouseMove += (_, e) => Follow(e.GetPosition(_canvas));
        _canvas.MouseLeftButtonUp += (_, _) => _service.Picked(_current);
        _canvas.MouseRightButtonUp += (_, _) => _service.Cancel();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _service.Cancel();
            }
            else if (e.Key == Key.Enter)
            {
                _service.Picked(_current);
            }
        };
        Closing += (_, e) =>
        {
            if (!_closing)
            {
                e.Cancel = true;
                _service.Cancel();
            }
        };
    }

    public DisplayInfo Display { get; }

    public void CloseOverlay()
    {
        _closing = true;
        Close();
    }

    private PixelRect Local(PixelRect screen) =>
        new(screen.Left - _origin.Left, screen.Top - _origin.Top, screen.Right - _origin.Left, screen.Bottom - _origin.Top);

    private void Follow(Point dip)
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var x = (int)(Display.Bounds.Left + (dip.X * scale)) - _origin.Left;
        var y = (int)(Display.Bounds.Top + (dip.Y * scale)) - _origin.Top;
        var half = Sample / 2;
        _zoomed.Source = CaptureService.ToBitmap(_frozen.Crop(new PixelRect(x - half, y - half, x + half + 1, y + half + 1)));
        var i = (Math.Clamp(y, 0, _frozen.Height - 1) * _frozen.Stride) + (Math.Clamp(x, 0, _frozen.Width - 1) * 4);
        _current = new Rgb(_frozen.Bgra[i + 2], _frozen.Bgra[i + 1], _frozen.Bgra[i]);
        _hex.Text = ColorFormats.Hex(_current);
        _swatch.Background = new SolidColorBrush(Color.FromRgb(_current.R, _current.G, _current.B));

        // Beside the pointer, flipped near the right and bottom edges.
        var size = new Size(Sample * Zoom + 14, Sample * Zoom + 40);
        var left = dip.X + 24 + size.Width > ActualWidth ? dip.X - 24 - size.Width : dip.X + 24;
        var top = dip.Y + 24 + size.Height > ActualHeight ? dip.Y - 24 - size.Height : dip.Y + 24;
        Canvas.SetLeft(_loupe, left);
        Canvas.SetTop(_loupe, top);
    }
}
