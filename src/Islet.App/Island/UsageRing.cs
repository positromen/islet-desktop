using System.Windows;
using System.Windows.Media;

namespace Islet.App.Island;

/// <summary>
/// The prototype's small circle beside the island: a black disc with a progress ring for how much
/// of Claude's 5-hour limit is used (blue, amber from 75%, red from 90%). Click opens Agents mode;
/// the tooltip has the numbers.
/// </summary>
public sealed class UsageRing : FrameworkElement
{
    private static readonly SolidColorBrush Disc = Frozen(Color.FromRgb(0, 0, 0));
    private static readonly Pen Edge = Frozen(new Pen(Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), 1));
    private static readonly Pen Track = Frozen(new Pen(Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), 3));
    private static readonly Pen Blue = Ring(Color.FromRgb(0x9D, 0xB5, 0xFF));
    private static readonly Pen Amber = Ring(Color.FromRgb(0xFF, 0xB0, 0x20));
    private static readonly Pen Red = Ring(Color.FromRgb(0xFF, 0x4D, 0x4F));

    private double _used;

    public UsageRing()
    {
        Cursor = System.Windows.Input.Cursors.Hand;
        System.Windows.Automation.AutomationProperties.SetName(this, "Claude usage");
    }

    /// <summary>Percentage of the limit used, 0–100.</summary>
    public double Used
    {
        get => _used;
        set
        {
            if (Math.Abs(_used - value) > 0.01)
            {
                _used = Math.Clamp(value, 0, 100);
                InvalidateVisual();
            }
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }

        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        drawingContext.DrawEllipse(Disc, Edge, centre, (size / 2) - 0.5, (size / 2) - 0.5);
        var radius = (size * 18 / 28 / 2) - 1.5;
        drawingContext.DrawEllipse(null, Track, centre, radius, radius);
        if (_used <= 0)
        {
            return;
        }

        var pen = _used >= 90 ? Red : _used >= 75 ? Amber : Blue;
        if (_used >= 99.9)
        {
            drawingContext.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }

        // Clockwise from twelve o'clock, like a conic gradient.
        var angle = _used / 100 * 2 * Math.PI;
        var start = new Point(centre.X, centre.Y - radius);
        var end = new Point(centre.X + (radius * Math.Sin(angle)), centre.Y - (radius * Math.Cos(angle)));
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(start, false, false);
            g.ArcTo(end, new Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
        }

        arc.Freeze();
        drawingContext.DrawGeometry(null, pen, arc);
    }

    private static Pen Ring(Color color) => Frozen(new Pen(Frozen(color), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    private static SolidColorBrush Frozen(Color color) => Frozen(new SolidColorBrush(color));

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
