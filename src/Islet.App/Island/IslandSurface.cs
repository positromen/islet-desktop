using System.Windows;
using System.Windows.Media;
using Islet.Core.Island;

namespace Islet.App.Island;

/// <summary>
/// ISL-01: draws the island shape (notch with concave ears, capsule, minimal) from the current
/// animated values. Only what's drawn hit-tests, and the layered window passes clicks through
/// everywhere else.
/// </summary>
public sealed class IslandSurface : FrameworkElement
{
    // A near-invisible pad makes the 5 DIP minimal bar easy to hover; alpha 1 still hit-tests.
    private static readonly Brush HitPad = Frozen(Color.FromArgb(1, 0, 0, 0));
    private const double MinimalHitDepth = 14;

    private ShapeTarget _shape;
    private IslandEdge _edge;
    private Brush _fill = Brushes.Black;
    private Pen? _stroke;

    /// <summary>Where the shape is, in this element's coordinates (content is laid out inside it).</summary>
    public Rect ShapeBounds { get; private set; }

    public void Update(ShapeTarget shape, IslandEdge edge, Color surface, double surfaceOpacity, Brush? stroke)
    {
        _shape = shape;
        _edge = edge;
        var alpha = (byte)Math.Clamp(Math.Round(255 * surfaceOpacity * shape.Opacity), 0, 255);
        _fill = Frozen(Color.FromArgb(alpha, surface.R, surface.G, surface.B));
        if (stroke is null || shape.Gap <= 0 || shape.Opacity < 0.01)
        {
            _stroke = null;
        }
        else
        {
            _stroke = new Pen(stroke, 1);
            _stroke.Freeze();
        }

        ShapeBounds = BoundsFor(shape);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (_shape.Opacity <= 0.001 || _shape.Along <= 0)
        {
            return;
        }

        if (_shape.Across < MinimalHitDepth)
        {
            drawingContext.DrawRectangle(HitPad, null, BoundsFor(_shape with { Across = MinimalHitDepth, Gap = 0 }));
        }

        drawingContext.DrawGeometry(_fill, _stroke, BuildGeometry());
    }

    private Rect BoundsFor(ShapeTarget s) => _edge switch
    {
        IslandEdge.Left => new Rect(s.Gap, (ActualHeight - s.Along) / 2, s.Across, s.Along),
        IslandEdge.Right => new Rect(ActualWidth - s.Gap - s.Across, (ActualHeight - s.Along) / 2, s.Across, s.Along),
        _ => new Rect((ActualWidth - s.Along) / 2, s.Gap, s.Along, s.Across),
    };

    private Geometry BuildGeometry()
    {
        var rect = ShapeBounds;
        var radius = Math.Min(_shape.CornerRadius, Math.Min(rect.Width, rect.Height) / 2);
        if (_shape.Gap > 0 || _shape.EarRadius <= 0)
        {
            var rounded = new RectangleGeometry(rect, radius, radius);
            rounded.Freeze();
            return rounded;
        }

        // Flush notch: square corners on the edge with concave ears into the screen edge,
        // rounded corners away from it. Built for the top edge, then rotated for side docks.
        var along = _edge == IslandEdge.Top ? rect.Width : rect.Height;
        var across = _edge == IslandEdge.Top ? rect.Height : rect.Width;
        var ear = Math.Min(_shape.EarRadius, across / 2);
        var r = Math.Min(radius, (across - ear) / 1.0);
        r = Math.Max(0, Math.Min(r, along / 2));

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(-ear, 0), isFilled: true, isClosed: true);
            g.ArcTo(new Point(0, ear), new Size(ear, ear), 0, false, SweepDirection.Clockwise, true, true);
            g.LineTo(new Point(0, across - r), true, true);
            g.ArcTo(new Point(r, across), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            g.LineTo(new Point(along - r, across), true, true);
            g.ArcTo(new Point(along, across - r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            g.LineTo(new Point(along, ear), true, true);
            g.ArcTo(new Point(along + ear, 0), new Size(ear, ear), 0, false, SweepDirection.Clockwise, true, true);
        }

        geometry.Transform = _edge switch
        {
            // Left edge: the top-edge drawing rotated 90° counter-clockwise, then flipped so ears touch x = 0.
            IslandEdge.Left => new MatrixTransform(new Matrix(0, 1, 1, 0, rect.Left, rect.Top)),
            IslandEdge.Right => new MatrixTransform(new Matrix(0, 1, -1, 0, rect.Right, rect.Top)),
            _ => new TranslateTransform(rect.Left, rect.Top),
        };
        geometry.Freeze();
        return geometry;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
