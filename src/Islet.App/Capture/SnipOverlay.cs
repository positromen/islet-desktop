using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Islet.Core.Capture;
using Islet.Core.Island;
using Islet.Platform.Capture;
using Islet.Platform.Displays;

namespace Islet.App.Capture;

public enum SnipMode
{
    Region,
    Window,
    Freeform,
}

/// <summary>
/// TLS-08: Ctrl+Alt+X. The screens are captured first (frozen), then one overlay per monitor shows
/// them dimmed. Region: drag a rectangle. Window: the window under the pointer lights up; click
/// it. Freeform: draw a shape (outside it is transparent). Full screen: the toolbar button. Esc or
/// a right click cancels. The result is exactly the frozen pixels, in physical pixels.
/// </summary>
public sealed class SnipSession
{
    private readonly List<SnipOverlay> _overlays = [];
    private readonly Action<CapturedImage?> _done;
    private bool _finished;

    private SnipSession(CapturedImage frozen, PixelRect origin, SnipMode mode, Action<CapturedImage?> done)
    {
        Frozen = frozen;
        Origin = origin;
        Mode = mode;
        _done = done;
    }

    /// <summary>The whole virtual screen as it was when the snip started.</summary>
    public CapturedImage Frozen { get; }

    /// <summary>Where <see cref="Frozen"/> starts on the virtual screen.</summary>
    public PixelRect Origin { get; }

    public SnipMode Mode { get; private set; }

    public static SnipSession Start(SnipMode mode, Action<CapturedImage?> done)
    {
        var (image, bounds) = ScreenCapture.AllScreens();
        var session = new SnipSession(image, bounds, mode, done);
        foreach (var display in Displays.All())
        {
            var overlay = new SnipOverlay(session, display);
            session._overlays.Add(overlay);
            overlay.Show();
        }

        session._overlays.FirstOrDefault(o => o.Display.IsPrimary)?.Activate();
        return session;
    }

    public void SetMode(SnipMode mode)
    {
        Mode = mode;
        foreach (var overlay in _overlays)
        {
            overlay.OnModeChanged();
        }
    }

    /// <summary>A rectangle on the virtual screen (also the developer menu's way in).</summary>
    public void FinishRegion(PixelRect screen) => Finish(screen.Width > 2 && screen.Height > 2 ? Frozen.Crop(Offset(screen)) : null);

    public void FinishFreeform(IReadOnlyList<Point> screenPoints)
    {
        if (screenPoints.Count < 3)
        {
            Finish(null);
            return;
        }

        var left = (int)Math.Floor(screenPoints.Min(p => p.X));
        var top = (int)Math.Floor(screenPoints.Min(p => p.Y));
        var bounds = new PixelRect(left, top, (int)Math.Ceiling(screenPoints.Max(p => p.X)), (int)Math.Ceiling(screenPoints.Max(p => p.Y)));
        if (bounds.Width < 3 || bounds.Height < 3)
        {
            Finish(null);
            return;
        }

        // Draw the crop through the shape: outside it stays transparent.
        var crop = Frozen.Crop(Offset(bounds));
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(screenPoints[0].X - left, screenPoints[0].Y - top), true, true);
            g.PolyLineTo([.. screenPoints.Skip(1).Select(p => new Point(p.X - left, p.Y - top))], true, false);
        }

        shape.Freeze();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(shape);
            dc.DrawImage(CaptureService.ToBitmap(crop), new Rect(0, 0, crop.Width, crop.Height));
            dc.Pop();
        }

        var target = new RenderTargetBitmap(crop.Width, crop.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var pixels = new byte[crop.Width * crop.Height * 4];
        new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, crop.Width * 4, 0);
        Finish(new CapturedImage(crop.Width, crop.Height, pixels));
    }

    public void FinishScreen(DisplayInfo display) => FinishRegion(display.Bounds);

    public void Cancel() => Finish(null);

    private PixelRect Offset(PixelRect screen) =>
        new(screen.Left - Origin.Left, screen.Top - Origin.Top, screen.Right - Origin.Left, screen.Bottom - Origin.Top);

    private void Finish(CapturedImage? result)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        foreach (var overlay in _overlays)
        {
            overlay.CloseOverlay();
        }

        _done(result);
    }
}

/// <summary>One monitor's dimmed, frozen copy with the selection drawn on top.</summary>
public sealed class SnipOverlay : Window
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly SolidColorBrush Dim = Frozen(Color.FromArgb(0x8C, 0, 0, 0));
    private static readonly SolidColorBrush Edge = Frozen(Color.FromRgb(0xF3, 0xF5, 0xF7));

    private readonly SnipSession _session;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, Cursor = Cursors.Cross };
    private readonly Image _frozen = new() { Stretch = Stretch.Fill };
    private readonly Path _dim = new() { Fill = Dim, IsHitTestVisible = false };
    private readonly Rectangle _box = new() { Stroke = Edge, StrokeThickness = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Polyline _lasso = new() { Stroke = Edge, StrokeThickness = 1.5, IsHitTestVisible = false };
    private readonly Border _size = new() { Background = Frozen(Color.FromArgb(0xD8, 0, 0, 0)), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly TextBlock _sizeText = new() { FontFamily = TextFont, FontSize = 12, Foreground = Edge };
    private readonly StackPanel _toolbar = new() { Orientation = Orientation.Horizontal };
    private readonly List<Point> _points = [];
    private Point? _start;
    private Rect? _hover;
    private bool _closing;

    public SnipOverlay(SnipSession session, DisplayInfo display)
    {
        _session = session;
        Display = display;
        Title = "Islet snip";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        UseLayoutRounding = true;

        // The frozen pixels of this monitor, shown 1:1 (physical), dimmed outside the selection.
        var crop = session.Frozen.Crop(new PixelRect(display.Bounds.Left - session.Origin.Left, display.Bounds.Top - session.Origin.Top, display.Bounds.Right - session.Origin.Left, display.Bounds.Bottom - session.Origin.Top));
        _frozen.Source = CaptureService.ToBitmap(crop);
        RenderOptions.SetBitmapScalingMode(_frozen, BitmapScalingMode.NearestNeighbor);
        _size.Child = _sizeText;
        var root = new Grid();
        root.Children.Add(_frozen);
        root.Children.Add(_canvas);
        _canvas.Children.Add(_dim);
        _canvas.Children.Add(_box);
        _canvas.Children.Add(_lasso);
        _canvas.Children.Add(_size);
        BuildToolbar();
        var bar = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(4),
            BorderBrush = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 18, 0, 0),
            Child = _toolbar,
            Visibility = display.IsPrimary ? Visibility.Visible : Visibility.Collapsed,
        };
        root.Children.Add(bar);
        Content = root;

        SourceInitialized += (_, _) =>
        {
            // Physical bounds, so the 1:1 frozen copy lines up with the real screen on any scale.
            var hwnd = new WindowInteropHelper(this).Handle;
            Islet.Platform.Windows.WindowStyles.Place(hwnd, display.Bounds.Left, display.Bounds.Top, display.Bounds.Width, display.Bounds.Height);
        };
        Loaded += (_, _) => UpdateDim();
        SizeChanged += (_, _) => UpdateDim();
        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += OnUp;
        _canvas.MouseRightButtonUp += (_, _) => _session.Cancel();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _session.Cancel();
                e.Handled = true;
            }
        };
        Closing += (_, e) =>
        {
            // Alt+F4 and the like cancel the snip instead of leaving the other monitors frozen.
            if (!_closing)
            {
                e.Cancel = true;
                _session.Cancel();
            }
        };
    }

    public DisplayInfo Display { get; }

    public void OnModeChanged()
    {
        _start = null;
        _hover = null;
        _points.Clear();
        _lasso.Points.Clear();
        _box.Visibility = Visibility.Collapsed;
        _size.Visibility = Visibility.Collapsed;
        BuildToolbar();
        UpdateDim();
    }

    public void CloseOverlay()
    {
        _closing = true;
        Close();
    }

    private void BuildToolbar()
    {
        _toolbar.Children.Clear();
        foreach (var (label, mode) in new (string, SnipMode?)[] { ("Region", SnipMode.Region), ("Window", SnipMode.Window), ("Freeform", SnipMode.Freeform), ("Full screen", null) })
        {
            var on = mode == _session.Mode;
            var chip = new Border
            {
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(2, 0, 2, 0),
                CornerRadius = new CornerRadius(14),
                Background = on ? Edge : Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = on ? Brushes.Black : Frozen(Color.FromRgb(0x8D, 0x95, 0xA3)), VerticalAlignment = VerticalAlignment.Center },
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, label);
            chip.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (mode is { } m)
                {
                    _session.SetMode(m);
                }
                else
                {
                    _session.FinishScreen(Display);
                }
            };
            _toolbar.Children.Add(chip);
        }

        _toolbar.Children.Add(new TextBlock { Text = "Esc to cancel", FontFamily = TextFont, FontSize = 12, Foreground = Frozen(Color.FromRgb(0x5B, 0x62, 0x70)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) });
    }

    private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    // Overlay DIPs → virtual-screen physical pixels.
    private Point ToScreen(Point dip) => new(Display.Bounds.Left + (dip.X * Scale), Display.Bounds.Top + (dip.Y * Scale));

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(_canvas);
        _canvas.CaptureMouse();
        if (_session.Mode == SnipMode.Window)
        {
            return;
        }

        _start = at;
        _points.Clear();
        _points.Add(ToScreen(at));
        _lasso.Points.Clear();
        _lasso.Points.Add(at);
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(_canvas);
        switch (_session.Mode)
        {
            case SnipMode.Window:
                var screen = ToScreen(at);
                var hwnd = ScreenCapture.TopLevelAt((int)screen.X, (int)screen.Y, new WindowInteropHelper(this).Handle);
                _hover = hwnd != 0 && ScreenCapture.WindowBounds(hwnd) is { } bounds ? ToDips(bounds) : null;
                ShowSelection(_hover);
                break;
            case SnipMode.Freeform when _start is not null:
                _lasso.Points.Add(at);
                _points.Add(ToScreen(at));
                break;
            case SnipMode.Region when _start is { } start:
                ShowSelection(new Rect(start, at));
                break;
            default:
                break;
        }
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        _canvas.ReleaseMouseCapture();
        var at = e.GetPosition(_canvas);
        switch (_session.Mode)
        {
            case SnipMode.Window when _hover is { } hover:
                _session.FinishRegion(ToPixels(hover));
                break;
            case SnipMode.Freeform when _start is not null:
                _session.FinishFreeform(_points);
                break;
            case SnipMode.Region when _start is { } start:
                _session.FinishRegion(ToPixels(new Rect(start, at)));
                break;
            default:
                break;
        }
    }

    private Rect ToDips(PixelRect r) =>
        new((r.Left - Display.Bounds.Left) / Scale, (r.Top - Display.Bounds.Top) / Scale, r.Width / Scale, r.Height / Scale);

    private PixelRect ToPixels(Rect dips)
    {
        var a = ToScreen(dips.TopLeft);
        var b = ToScreen(dips.BottomRight);
        return new PixelRect((int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X), (int)Math.Round(b.Y));
    }

    private void ShowSelection(Rect? selection)
    {
        if (selection is not { } r || r.Width < 1 || r.Height < 1)
        {
            _box.Visibility = Visibility.Collapsed;
            _size.Visibility = Visibility.Collapsed;
            UpdateDim();
            return;
        }

        _box.Visibility = Visibility.Visible;
        Canvas.SetLeft(_box, r.Left);
        Canvas.SetTop(_box, r.Top);
        _box.Width = r.Width;
        _box.Height = r.Height;
        var pixels = ToPixels(r);
        _sizeText.Text = $"{pixels.Width} × {pixels.Height}";
        _size.Visibility = Visibility.Visible;
        Canvas.SetLeft(_size, r.Left);
        Canvas.SetTop(_size, r.Top > 28 ? r.Top - 26 : r.Bottom + 6);
        UpdateDim(r);
    }

    // Dim everything but the selection (a rectangle with a hole).
    private void UpdateDim(Rect? hole = null)
    {
        var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        _dim.Data = hole is { } h ? new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(h)) : all;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
