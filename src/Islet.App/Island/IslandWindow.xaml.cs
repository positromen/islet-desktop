using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Motion;
using Islet.Platform.Windows;

namespace Islet.App.Island;

/// <summary>
/// One island on one display: a transparent, topmost window that never takes focus
/// (WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW). The shape springs toward <see cref="SetTarget"/>.
/// </summary>
public partial class IslandWindow : Window, IAnimated
{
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
    private bool _reducedMotion;

    public IslandWindow(RenderLoop renderLoop)
    {
        _renderLoop = renderLoop;
        InitializeComponent();
        var start = IslandLayout.For(IslandStyle.Notch, IslandState.Collapsed, IslandEdge.Top);
        _along = _springs.Add(new Spring(start.Along, SpringParameters.Smooth, 0.05));
        _across = _springs.Add(new Spring(start.Across, SpringParameters.Smooth, 0.05));
        _radius = _springs.Add(new Spring(start.CornerRadius, SpringParameters.Smooth, 0.05));
        _gap = _springs.Add(new Spring(start.Gap, SpringParameters.Smooth, 0.05));
        _ear = _springs.Add(new Spring(start.EarRadius, SpringParameters.Smooth, 0.05));
        _opacity = _springs.Add(new Spring(start.Opacity, SpringParameters.Smooth, 0.002));
        SizeChanged += (_, _) => Redraw();
    }

    public string? DisplayName { get; set; }

    public IslandEdge Edge => _edge;

    /// <summary>Reduced motion or safe mode: jump to targets instead of springing.</summary>
    public bool ReducedMotion
    {
        get => _reducedMotion;
        set => _reducedMotion = value;
    }

    public nint Handle => new WindowInteropHelper(this).Handle;

    public void SetEdge(IslandEdge edge)
    {
        _edge = edge;
        var (along, across) = IslandLayout.WindowSize(edge);
        (Width, Height) = edge == IslandEdge.Top ? (along, across) : (across, along);
    }

    public void SetPalette(IslandPalette palette, double surfaceOpacity)
    {
        _palette = palette;
        _surfaceOpacity = surfaceOpacity;
        AccentDot.Fill = new SolidColorBrush(palette.Accent);
        Redraw();
    }

    public void SetTarget(ShapeTarget target, SpringParameters motion)
    {
        _springs.Parameters = motion;
        _along.SetTarget(target.Along);
        _across.SetTarget(target.Across);
        _radius.SetTarget(target.CornerRadius);
        _gap.SetTarget(target.Gap);
        _ear.SetTarget(target.EarRadius);
        _opacity.SetTarget(target.Opacity);
        if (_reducedMotion || !IsVisible)
        {
            _springs.SnapAll();
            Redraw();
            return;
        }

        if (!_springs.IsAtRest)
        {
            _renderLoop.Start(this);
        }
    }

    public bool Tick(double seconds)
    {
        _springs.Step(seconds);
        Redraw();
        if (_springs.IsAtRest)
        {
            Serilog.Log.Debug("Island at rest: {Along}x{Across} r{Radius} gap{Gap} opacity{Opacity} surface{Surface}", _along.Value, _across.Value, _radius.Value, _gap.Value, _opacity.Value, _surfaceOpacity);
        }

        return !_springs.IsAtRest;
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

        // M1: the collapsed island shows the accent dot only (DESIGN.md §4.1).
        var bounds = Surface.ShapeBounds;
        var showDot = shape.Across >= 20 && shape.Opacity > 0.5;
        AccentDot.Visibility = showDot ? Visibility.Visible : Visibility.Hidden;
        AccentDot.Opacity = shape.Opacity;
        if (_edge == IslandEdge.Top)
        {
            Canvas.SetLeft(AccentDot, bounds.Right - Math.Max(bounds.Height / 2, 14) - (AccentDot.Width / 2));
            Canvas.SetTop(AccentDot, bounds.Top + ((bounds.Height - AccentDot.Height) / 2));
        }
        else
        {
            Canvas.SetLeft(AccentDot, bounds.Left + ((bounds.Width - AccentDot.Width) / 2));
            Canvas.SetTop(AccentDot, bounds.Bottom - Math.Max(bounds.Width / 2, 14) - (AccentDot.Height / 2));
        }
    }
}
