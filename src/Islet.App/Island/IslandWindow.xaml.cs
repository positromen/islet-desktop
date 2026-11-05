using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Motion;
using Islet.Platform.Windows;

namespace Islet.App.Island;

/// <summary>
/// One island on one display: a transparent, topmost window that never takes focus from the mouse
/// (WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW). The shape springs toward its target; content follows the
/// DESIGN.md §5.2 sequence (fade out 90 ms → shape springs → fade in 120 ms at ~85%).
/// </summary>
public partial class IslandWindow : Window, IAnimated
{
    private const double FadeOutSeconds = 0.09;
    private const double FadeInSeconds = 0.12;
    private const double ContentPadding = 16;

    private readonly RenderLoop _renderLoop;
    private readonly SpringSet _springs = new();
    private readonly Spring _along;
    private readonly Spring _across;
    private readonly Spring _radius;
    private readonly Spring _gap;
    private readonly Spring _ear;
    private readonly Spring _opacity;
    private IslandEdge _edge = IslandEdge.Top;
    private IslandPalette? _palette;
    private double _surfaceOpacity = 1;
    private ShapeTarget _target;
    private double _startAlong;
    private IslandState _wantedContent = IslandState.Collapsed;
    private IslandState _shownContent = IslandState.Collapsed;
    private double _contentOpacity;
    private DragKind _dragging;
    private Point _dragStart;

    public IslandWindow(RenderLoop renderLoop)
    {
        _renderLoop = renderLoop;
        InitializeComponent();
        PeekLine.FontFamily = IslandFonts.TextWithIcons;
        GripGlyph.FontFamily = IslandFonts.Icons;
        var start = IslandLayout.For(IslandStyle.Notch, IslandState.Collapsed, IslandEdge.Top);
        _target = start;
        _along = _springs.Add(new Spring(start.Along, SpringParameters.Smooth, 0.05));
        _across = _springs.Add(new Spring(start.Across, SpringParameters.Smooth, 0.05));
        _radius = _springs.Add(new Spring(start.CornerRadius, SpringParameters.Smooth, 0.05));
        _gap = _springs.Add(new Spring(start.Gap, SpringParameters.Smooth, 0.05));
        _ear = _springs.Add(new Spring(start.EarRadius, SpringParameters.Smooth, 0.05));
        _opacity = _springs.Add(new Spring(start.Opacity, SpringParameters.Smooth, 0.002));
        SizeChanged += (_, _) => Redraw();

        Root.MouseEnter += (_, _) => PointerEntered?.Invoke(this, EventArgs.Empty);
        Root.MouseLeave += (_, _) => PointerExited?.Invoke(this, EventArgs.Empty);
        Root.MouseLeftButtonDown += (_, e) => Clicked?.Invoke(this, e.ClickCount);
        Root.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            RightClicked?.Invoke(this, EventArgs.Empty);
        };
        Root.PreviewMouseWheel += (_, e) => Wheel?.Invoke(this, e);
        Root.MouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                MiddleClicked?.Invoke(this, EventArgs.Empty);
            }
        };
        Usage.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true; // Not a click on the island itself.
            UsageClicked?.Invoke(this, EventArgs.Empty);
        };
        PreviewKeyDown += (_, e) => KeyPressed?.Invoke(this, e);
        IsKeyboardFocusWithinChanged += (_, e) => KeyboardFocusChanged?.Invoke(this, (bool)e.NewValue);
        DpiChanged += (_, _) => DisplayChanged?.Invoke(this, EventArgs.Empty);

        // TLS-22: files dragged over the island open the shelf; dropped, they stay there.
        Root.AllowDrop = true;
        Root.DragEnter += (_, e) =>
        {
            e.Effects = Welcome(e) ? DragDropEffects.Copy : DragDropEffects.None;
            if (e.Effects != DragDropEffects.None)
            {
                FilesDragEntered?.Invoke(this, EventArgs.Empty);
            }

            e.Handled = true;
        };
        Root.DragOver += (_, e) =>
        {
            e.Effects = Welcome(e) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Root.DragLeave += (_, e) =>
        {
            FilesDragLeft?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        };
        Root.Drop += (_, e) =>
        {
            if (Welcome(e) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            {
                FilesDropped?.Invoke(this, paths);
            }

            e.Handled = true;
        };

        // Alt+drag moves the island along its edge (ISL-04).
        Root.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                _dragging = DragKind.Move;
                Root.CaptureMouse();
                e.Handled = true;
            }
        };
        ResizeGrip.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragging = DragKind.Resize;
            _dragStart = e.GetPosition(this);
            ResizeGrip.CaptureMouse();
            e.Handled = true;
        };
        PreviewMouseMove += (_, e) =>
        {
            if (_dragging == DragKind.Move)
            {
                MoveDragged?.Invoke(this, PointToScreen(e.GetPosition(this)));
            }
            else if (_dragging == DragKind.Resize)
            {
                var now = e.GetPosition(this);
                ResizeDragged?.Invoke(this, (_edge == IslandEdge.Top ? now.X - _dragStart.X : now.Y - _dragStart.Y) * 2);
                _dragStart = now;
            }
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_dragging == DragKind.None)
            {
                return;
            }

            var kind = _dragging;
            _dragging = DragKind.None;
            Mouse.Capture(null);
            e.Handled = true;
            DragEnded?.Invoke(this, kind == DragKind.Move);
        };
    }

    private enum DragKind
    {
        None,
        Move,
        Resize,
    }

    /// <summary>Alt+drag: the pointer in screen pixels.</summary>
    public event EventHandler<Point>? MoveDragged;

    /// <summary>Resize grip: change in expanded width (DIP).</summary>
    public event EventHandler<double>? ResizeDragged;

    /// <summary>A drag finished; true for a move, false for a resize.</summary>
    public event EventHandler<bool>? DragEnded;

    /// <summary>The window's DPI changed (moved to another display or scaling changed).</summary>
    public event EventHandler? DisplayChanged;

    public event EventHandler<bool>? KeyboardFocusChanged;

    public event EventHandler? RightClicked;

    public event EventHandler? MiddleClicked;

    public event EventHandler<MouseWheelEventArgs>? Wheel;

    public event EventHandler? PointerEntered;

    public event EventHandler? PointerExited;

    /// <summary>Left button down; the argument is the click count (2 = double click).</summary>
    public event EventHandler<int>? Clicked;

    public event EventHandler<KeyEventArgs>? KeyPressed;

    public event EventHandler? FilesDragEntered;

    public event EventHandler? FilesDragLeft;

    public event EventHandler<string[]>? FilesDropped;

    /// <summary>Whether a file drop would be kept (the shelf is on and the drag isn't its own).</summary>
    public Func<bool> AcceptsFiles { get; set; } = () => false;

    public string? DisplayName { get; set; }

    public IslandEdge Edge => _edge;

    /// <summary>Reduced motion or safe mode: the shape jumps; content only cross-fades.</summary>
    public bool ReducedMotion { get; set; }

    public nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>The shape's bounds in this window's DIPs.</summary>
    public Rect ShapeBounds => Surface.ShapeBounds;

    private bool Welcome(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && AcceptsFiles();

    public void SetEdge(IslandEdge edge)
    {
        _edge = edge;
        var (along, across) = IslandLayout.WindowSize(edge);
        (Width, Height) = edge == IslandEdge.Top ? (along, across) : (across, along);
    }

    public void SetPalette(IslandPalette palette, double surfaceOpacity)
    {
        ArgumentNullException.ThrowIfNull(palette);
        _palette = palette;
        _surfaceOpacity = surfaceOpacity;
        AccentDot.Fill = new SolidColorBrush(palette.Accent);
        PeekLine.Foreground = palette.TextPrimary;
        ExpandedHost.Foreground = palette.TextPrimary;
        Redraw();
    }

    public void SetPeekText(string text) => PeekLine.Text = text;

    /// <summary>A banner row in place of the peek line (top edge only; the side islands are too narrow).</summary>
    public void SetBanner(Islet.Core.Activities.ActivityBanner? banner, string? glyph, Color accent, ImageSource? art)
    {
        Banner.Show(banner, glyph, accent, art);
        Redraw();
    }

    /// <summary>The usage ring beside the island: percent of the limit used, or null to hide it.</summary>
    public void SetUsage(double? used, string? tooltip)
    {
        _usage = used;
        Usage.Used = used ?? 0;
        Usage.ToolTip = tooltip;
        Redraw();
    }

    /// <summary>The usage ring was clicked (the island opens Agents mode).</summary>
    public event EventHandler? UsageClicked;

    private double? _usage;

    private bool BannerShown => Banner.Banner is not null && _edge == IslandEdge.Top && _shownContent == IslandState.Peek;

    public void SetGlow(Color? color) => Surface.SetGlow(color);

    private float[]? _bars;
    private Brush? _barBrush;

    /// <summary>MUS-07: five levels (0–1) shown instead of the accent dot; null hides them.</summary>
    public void SetBars(float[]? levels, Color color)
    {
        _bars = levels;
        if (_barBrush is not SolidColorBrush b || b.Color != color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            _barBrush = brush;
        }

        UpdateBars();
    }

    private void UpdateBars()
    {
        // A banner keeps the bars only for Now playing; the others use the right end themselves.
        var show = _bars is not null && _shownContent != IslandState.Expanded && _across.Value >= 20 && _opacity.Value > 0.5
            && !(BannerShown && Banner.Banner!.Kind != Islet.Core.Activities.BannerKind.NowPlaying);
        Bars.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        AccentDot.Visibility = show ? Visibility.Hidden : AccentDot.Visibility;
        if (!show)
        {
            return;
        }

        var bounds = Surface.ShapeBounds;
        var inset = Math.Max(Math.Min(bounds.Width, bounds.Height) / 2, 14);
        for (var i = 0; i < Bars.Children.Count; i++)
        {
            var bar = (System.Windows.Shapes.Rectangle)Bars.Children[i];
            bar.Fill = _barBrush;
            bar.Height = 3 + (11 * Math.Clamp(_bars![i], 0, 1));
        }

        if (_edge == IslandEdge.Top)
        {
            Canvas.SetLeft(Bars, bounds.Right - inset - 11);
            Canvas.SetTop(Bars, bounds.Top + ((bounds.Height - Bars.Height) / 2));
        }
        else
        {
            Canvas.SetLeft(Bars, bounds.Left + ((bounds.Width - 23) / 2));
            Canvas.SetTop(Bars, bounds.Bottom - inset - 7);
        }
    }

    public void SetExpandedContent(object content) => ExpandedHost.Content = content;

    public void SetTarget(ShapeTarget target, IslandState content, SpringParameters motion)
    {
        _target = target;
        _startAlong = _along.Value;
        _wantedContent = content;
        _springs.Parameters = motion;
        _along.SetTarget(target.Along);
        _across.SetTarget(target.Across);
        _radius.SetTarget(target.CornerRadius);
        _gap.SetTarget(target.Gap);
        _ear.SetTarget(target.EarRadius);
        _opacity.SetTarget(target.Opacity);

        if (!IsVisible)
        {
            _springs.SnapAll();
            _shownContent = content;
            _contentOpacity = 0;
            Redraw();
            return;
        }

        if (ReducedMotion)
        {
            _springs.SnapAll();
        }

        _renderLoop.Start(this);
    }

    public bool Tick(double seconds)
    {
        _springs.Step(seconds);
        var progress = Math.Abs(_target.Along - _startAlong) < 1
            ? 1
            : 1 - (Math.Abs(_along.Value - _target.Along) / Math.Abs(_target.Along - _startAlong));

        if (_shownContent != _wantedContent)
        {
            // Old content fades out first; then swap.
            _contentOpacity = Math.Max(0, _contentOpacity - (seconds / FadeOutSeconds));
            if (_contentOpacity <= 0)
            {
                _shownContent = _wantedContent;
            }
        }
        else if (progress >= 0.85 || ReducedMotion)
        {
            _contentOpacity = Math.Min(1, _contentOpacity + (seconds / FadeInSeconds));
        }

        Redraw();
        return !_springs.IsAtRest || _shownContent != _wantedContent || _contentOpacity < 1;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(Handle, clickThrough: false);
    }

    protected override void OnClosed(EventArgs e)
    {
        _renderLoop.Stop(this);
        base.OnClosed(e);
    }

    private void Redraw()
    {
        if (_palette is null)
        {
            return;
        }

        var shape = new ShapeTarget(_along.Value, _across.Value, _radius.Value, _gap.Value, _ear.Value, Math.Clamp(_opacity.Value, 0, 1));
        Surface.Width = ActualWidth;
        Surface.Height = ActualHeight;
        Surface.Update(shape, _edge, _palette.Surface, _surfaceOpacity, _palette.Stroke);

        var bounds = Surface.ShapeBounds;
        var fade = _contentOpacity * shape.Opacity;

        // Collapsed and peek show the accent dot at the trailing end (DESIGN.md §4.1).
        var dotVisible = _shownContent != IslandState.Expanded && shape.Across >= 20 && shape.Opacity > 0.5 && !BannerShown;
        AccentDot.Visibility = dotVisible ? Visibility.Visible : Visibility.Hidden;
        AccentDot.Opacity = shape.Opacity;
        var inset = Math.Max(Math.Min(bounds.Width, bounds.Height) / 2, 14);
        if (_edge == IslandEdge.Top)
        {
            Canvas.SetLeft(AccentDot, bounds.Right - inset - (AccentDot.Width / 2));
            Canvas.SetTop(AccentDot, bounds.Top + ((bounds.Height - AccentDot.Height) / 2));
        }
        else
        {
            Canvas.SetLeft(AccentDot, bounds.Left + ((bounds.Width - AccentDot.Width) / 2));
            Canvas.SetTop(AccentDot, bounds.Bottom - inset - (AccentDot.Height / 2));
        }

        UpdateBars();

        // The usage ring sits just left of the pill (top edge), never beside the expanded card.
        var ring = _usage is not null && _edge == IslandEdge.Top && _shownContent != IslandState.Expanded && _wantedContent != IslandState.Expanded && shape.Opacity > 0.5 && shape.Across >= 20;
        Usage.Visibility = ring ? Visibility.Visible : Visibility.Collapsed;
        if (ring)
        {
            var size = Math.Clamp(shape.Across - 2, 26, 34);
            Usage.Width = size;
            Usage.Height = size;
            Usage.Opacity = shape.Opacity;
            Canvas.SetLeft(Usage, bounds.Left - _ear.Value - 8 - size);
            Canvas.SetTop(Usage, bounds.Top + Math.Max(1, (Math.Min(bounds.Height, 38) - size) / 2));
        }

        // Peek: a banner row across the whole pill, or one line left of the dot.
        var banner = BannerShown;
        Banner.Visibility = banner ? Visibility.Visible : Visibility.Collapsed;
        Banner.Opacity = banner ? fade : 0;
        if (banner)
        {
            Banner.Width = bounds.Width;
            Banner.Height = bounds.Height;
            Canvas.SetLeft(Banner, bounds.Left);
            Canvas.SetTop(Banner, bounds.Top);
        }

        PeekLine.Opacity = _shownContent == IslandState.Peek && !banner ? fade : 0;
        if (_shownContent == IslandState.Peek && !banner)
        {
            PeekLine.Width = Math.Max(0, bounds.Width - (2 * inset) - 12);
            Canvas.SetLeft(PeekLine, bounds.Left + inset);
            Canvas.SetTop(PeekLine, bounds.Top + ((bounds.Height - 16) / 2));
        }

        // Expanded: laid out for the final size so it doesn't re-measure every frame.
        var expanded = _shownContent == IslandState.Expanded;
        ExpandedHost.Opacity = expanded ? fade : 0;
        ExpandedHost.IsHitTestVisible = expanded && fade > 0.5;
        ExpandedHost.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (expanded)
        {
            var final = _edge == IslandEdge.Top
                ? new Size(_target.Along, _target.Across)
                : new Size(_target.Across, _target.Along);
            ExpandedHost.Width = Math.Max(0, final.Width - (2 * ContentPadding));
            ExpandedHost.Height = Math.Max(0, final.Height - (2 * ContentPadding));
            Canvas.SetLeft(ExpandedHost, bounds.Left + ContentPadding);
            Canvas.SetTop(ExpandedHost, bounds.Top + ContentPadding);
        }

        ResizeGrip.Visibility = expanded && fade > 0.5 ? Visibility.Visible : Visibility.Collapsed;
        if (ResizeGrip.Visibility == Visibility.Visible)
        {
            GripGlyph.Foreground = _palette.TextSecondary;
            ResizeGrip.Cursor = _edge == IslandEdge.Top ? Cursors.SizeWE : Cursors.SizeNS;
            Canvas.SetLeft(ResizeGrip, bounds.Right - ResizeGrip.Width - 6);
            Canvas.SetTop(ResizeGrip, bounds.Bottom - ResizeGrip.Height - 6);
        }
    }
}
