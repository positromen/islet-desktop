using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Islet.Core.SystemStatus;

namespace Islet.App.SystemStatus;

/// <summary>One line on a <see cref="LineChart"/>.</summary>
public sealed record ChartLine(Func<MinuteRow, double?> Value, Brush Stroke, bool Fill);

/// <summary>
/// SYS-15: a small line chart drawn in OnRender (no per-point elements, no chart library). Up to
/// two 2 px lines over a time range, dotted guides at 0, half and full scale, and a hover
/// crosshair: <see cref="Hovered"/> reports the minute under the pointer so the card can show it.
/// </summary>
public sealed class LineChart : FrameworkElement
{
    public static readonly DependencyProperty GuideBrushProperty = DependencyProperty.Register(
        nameof(GuideBrush), typeof(Brush), typeof(LineChart), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        nameof(SurfaceBrush), typeof(Brush), typeof(LineChart), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    private IReadOnlyList<MinuteRow> _rows = [];
    private IReadOnlyList<ChartLine> _lines = [];
    private DateTimeOffset _from;
    private DateTimeOffset _to;
    private double _max = 100;
    private MinuteRow? _hover;

    /// <summary>The minute under the pointer, or null when it leaves.</summary>
    public event EventHandler<MinuteRow?>? Hovered;

    public Brush GuideBrush
    {
        get => (Brush)GetValue(GuideBrushProperty);
        set => SetValue(GuideBrushProperty, value);
    }

    /// <summary>The card colour, used for the ring round the hover marker.</summary>
    public Brush SurfaceBrush
    {
        get => (Brush)GetValue(SurfaceBrushProperty);
        set => SetValue(SurfaceBrushProperty, value);
    }

    public void Show(IReadOnlyList<MinuteRow> rows, DateTimeOffset from, DateTimeOffset to, double max, params IReadOnlyList<ChartLine> lines)
    {
        _rows = rows;
        _from = from;
        _to = to;
        _max = max;
        _lines = lines;
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        var span = (_to - _from).TotalSeconds;
        if (ActualWidth <= 0 || span <= 0)
        {
            return;
        }

        var at = _from.AddSeconds(span * Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1));
        var nearest = _rows.Count == 0 ? null : _rows.MinBy(r => Math.Abs((r.Minute - at).TotalSeconds));
        if (nearest is not null && (nearest.Minute - at).Duration() > HistoryChart.Gap + TimeSpan.FromSeconds(span / Math.Max(1, ActualWidth) * 4))
        {
            nearest = null;
        }

        SetHover(nearest);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(null);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        // A transparent fill so the whole plot takes the pointer, not just the lines.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
        var guide = new Pen(GuideBrush, 1) { DashStyle = DashStyles.Dot };
        guide.Freeze();
        foreach (var y in new[] { 0.5, Math.Round(height / 2) + 0.5, height - 0.5 })
        {
            drawingContext.DrawLine(guide, new Point(0, y), new Point(width, y));
        }

        foreach (var line in _lines)
        {
            var pen = new Pen(line.Stroke, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            Brush? fill = null;
            if (line.Fill && line.Stroke is SolidColorBrush solid)
            {
                var colour = solid.Color;
                fill = new LinearGradientBrush(Color.FromArgb(0x40, colour.R, colour.G, colour.B), Color.FromArgb(0x00, colour.R, colour.G, colour.B), 90);
                fill.Freeze();
            }

            foreach (var segment in HistoryChart.Segments(_rows, line.Value, _from, _to, width, height, _max))
            {
                if (segment.Count == 1)
                {
                    drawingContext.DrawEllipse(line.Stroke, null, new Point(segment[0].X, segment[0].Y), 2, 2);
                    continue;
                }

                if (fill is not null)
                {
                    drawingContext.DrawGeometry(fill, null, Geometry(segment, height, closed: true));
                }

                drawingContext.DrawGeometry(null, pen, Geometry(segment, height, closed: false));
            }
        }

        DrawHover(drawingContext, width, height);
    }

    private void DrawHover(DrawingContext drawingContext, double width, double height)
    {
        if (_hover is null)
        {
            return;
        }

        var span = (_to - _from).TotalSeconds;
        var x = Math.Round(width * (_hover.Minute - _from).TotalSeconds / span) + 0.5;
        var cross = new Pen(GuideBrush, 1);
        cross.Freeze();
        drawingContext.DrawLine(cross, new Point(x, 0), new Point(x, height));
        var ring = new Pen(SurfaceBrush, 2);
        ring.Freeze();
        foreach (var line in _lines)
        {
            if (line.Value(_hover) is { } v)
            {
                var y = height - (height * Math.Clamp(v, 0, _max) / _max);
                drawingContext.DrawEllipse(line.Stroke, ring, new Point(x, y), 4, 4);
            }
        }
    }

    private void SetHover(MinuteRow? row)
    {
        if (row == _hover)
        {
            return;
        }

        _hover = row;
        InvalidateVisual();
        Hovered?.Invoke(this, row);
    }

    private static StreamGeometry Geometry(IReadOnlyList<ChartPoint> points, double height, bool closed)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(closed ? new Point(points[0].X, height) : new Point(points[0].X, points[0].Y), closed, closed);
            if (closed)
            {
                context.LineTo(new Point(points[0].X, points[0].Y), false, false);
            }

            for (var i = 1; i < points.Count; i++)
            {
                context.LineTo(new Point(points[i].X, points[i].Y), true, true);
            }

            if (closed)
            {
                context.LineTo(new Point(points[^1].X, height), false, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }
}
