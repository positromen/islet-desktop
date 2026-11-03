using System.Windows;
using System.Windows.Media;
using Islet.Core.Pet;

namespace Islet.App.Pet;

/// <summary>
/// PET-01/11: draws Pip from a <see cref="PipPose"/> as a vector rig (SPEC §4.6). Rig units are
/// DIPs at 100%: the origin is the ground point between the feet, y grows downward, and Pip is
/// 64 tall. Static parts are built and frozen once; only the face changes per frame.
/// </summary>
public sealed class PipVisual : FrameworkElement
{
    public const double RigHeight = 64;

    private static readonly Brush Body = Frozen(Color.FromRgb(0xE9, 0xDC, 0xC8));
    private static readonly Brush Shade = Frozen(Color.FromRgb(0xCF, 0xBD, 0xA5));
    private static readonly Brush Eye = Frozen(Color.FromRgb(0x1B, 0x1D, 0x22));
    private static readonly Brush Highlight = Frozen(Colors.White);
    private static readonly Brush Leaf = Frozen(Color.FromRgb(0x5B, 0xC4, 0x89));
    private static readonly Brush LeafShade = Frozen(Color.FromRgb(0x3F, 0x9E, 0x69));
    private static readonly Brush Coral = Frozen(Color.FromRgb(0xFF, 0x7A, 0x6B));
    private static readonly Brush MouthInside = Frozen(Color.FromRgb(0x6B, 0x2E, 0x2A));
    private static readonly Brush Sweat = Frozen(Color.FromRgb(0x8F, 0xD3, 0xFF));
    private static readonly Pen Outline = FrozenPen(Color.FromArgb(0x66, 0x3B, 0x35, 0x2F), 1.5);
    private static readonly Pen Ink = FrozenPen(Color.FromArgb(0xE6, 0x3B, 0x35, 0x2F), 1.6);
    private static readonly Pen Brow = FrozenPen(Color.FromArgb(0x8C, 0x3B, 0x35, 0x2F), 1.6);
    private static readonly Pen Frame = FrozenPen(Color.FromArgb(0xD9, 0x3B, 0x35, 0x2F), 1.3);
    private static readonly Pen Stem = FrozenPen(Color.FromRgb(0x3F, 0x9E, 0x69), 1.8);
    private static readonly Pen SpiralPen = FrozenPen(Color.FromRgb(0x1B, 0x1D, 0x22), 1.4);

    private static readonly Geometry BodyShape = Freeze(Geometry.Parse("M -1,-49 C 16,-49 27,-37 27,-23 C 27,-11 17,-5 0,-5 C -17,-5 -27,-11 -27,-23 C -27,-37 -17,-49 -1,-49 Z"));
    private static readonly Geometry BodyShadeShape = Freeze(Geometry.Parse("M -25,-17 C -20,-8 -10,-6 0,-6 C 10,-6 20,-8 25,-17 C 18,-11 9,-9 0,-9 C -9,-9 -18,-11 -25,-17 Z"));
    private static readonly Geometry StemShape = Freeze(Geometry.Parse("M 0,-48 C 0,-52 1,-55 1,-57"));
    private static readonly Geometry LeftLeaf = Freeze(Geometry.Parse("M 1,-57 C -2,-63 -8,-64 -11,-61 C -8,-56 -3,-55 1,-57 Z"));
    private static readonly Geometry RightLeaf = Freeze(Geometry.Parse("M 1,-57 C 3,-64 9,-66 12,-63 C 10,-58 5,-56 1,-57 Z"));
    private static readonly Geometry Heart = Freeze(Geometry.Parse("M 0,4 C -7,-1 -7,-6 -3.5,-6 C -1.5,-6 0,-4.5 0,-3 C 0,-4.5 1.5,-6 3.5,-6 C 7,-6 7,-1 0,4 Z"));
    private static readonly Geometry Star = Freeze(Geometry.Parse("M 0,-3.2 L 0.8,-0.8 L 3.2,0 L 0.8,0.8 L 0,3.2 L -0.8,0.8 L -3.2,0 L -0.8,-0.8 Z"));
    private static readonly Geometry SweatDrop = Freeze(Geometry.Parse("M 0,-4 C 2,-1 3,1 3,2 C 3,4 1.5,5 0,5 C -1.5,5 -3,4 -3,2 C -3,1 -2,-1 0,-4 Z"));
    private static readonly Geometry SpiralShape = Freeze(BuildSpiral());

    private const double EyeX = 11;
    private const double EyeY = -29;
    private const double EyeRx = 6.2;
    private const double EyeRy = 7.4;

    private PipPose _pose;
    private double _scale = 1;
    private Brush _glow = Frozen(Color.FromRgb(0x2F, 0xD3, 0xC0));

    /// <summary>Where the ground point sits in this element, in DIPs.</summary>
    public Point Ground { get; set; }

    public double Scale
    {
        get => _scale;
        set
        {
            _scale = value;
            InvalidateVisual();
        }
    }

    public void SetAccent(Color accent) => _glow = Frozen(accent);

    public void Show(PipPose pose)
    {
        _pose = pose;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        Draw(drawingContext, _pose, Ground, _scale, _glow);
    }

    /// <summary>Draws one pose; also used for the developer sprite sheet.</summary>
    public static void Draw(DrawingContext dc, PipPose pose, Point ground, double scale, Brush glow)
    {
        ArgumentNullException.ThrowIfNull(dc);
        var face = pose.Face;
        var root = new Matrix();
        root.Scale(pose.Facing * scale, scale);
        root.Translate(ground.X, ground.Y);
        dc.PushTransform(new MatrixTransform(root));

        // Feet stay on the ground; the body breathes and bobs above them.
        dc.DrawEllipse(Shade, Outline, new Point(-11, -4 - pose.LeftFootLift), 7, 4);
        dc.DrawEllipse(Shade, Outline, new Point(11, -4 - pose.RightFootLift), 7, 4);

        var body = new Matrix();
        body.Scale(pose.BreathX, pose.BreathY);
        body.RotateAt(face.HeadTilt, 0, -5);
        body.Translate(0, pose.Bob);
        dc.PushTransform(new MatrixTransform(body));

        dc.DrawGeometry(null, Stem, StemShape);
        dc.DrawGeometry(Leaf, Outline, LeftLeaf);
        dc.DrawGeometry(LeafShade, Outline, RightLeaf);
        if (pose.SproutGlow > 0.01)
        {
            dc.PushOpacity(pose.SproutGlow);
            dc.DrawEllipse(glow, null, new Point(11.5, -63), 2.6, 2.6);
            dc.PushOpacity(0.35);
            dc.DrawEllipse(glow, null, new Point(11.5, -63), 4.6, 4.6);
            dc.Pop();
            dc.Pop();
        }

        dc.DrawGeometry(Body, Outline, BodyShape);
        dc.DrawGeometry(Shade, null, BodyShadeShape);

        if (face.Cheeks > 0.01)
        {
            dc.PushOpacity(0.6 * face.Cheeks);
            dc.DrawEllipse(Coral, null, new Point(-19, -20), 4.5, 2.8);
            dc.DrawEllipse(Coral, null, new Point(19, -20), 4.5, 2.8);
            dc.Pop();
        }

        var look = new Vector(pose.LookX * 2 * pose.Facing, pose.LookY * 1.5);
        DrawEye(dc, new Point(-EyeX, EyeY) + look, face, pose.Lid, left: true);
        DrawEye(dc, new Point(EyeX, EyeY) + look, face, pose.Lid, left: false);
        DrawBrows(dc, face);
        DrawMouth(dc, face);

        if (face.Glasses)
        {
            dc.DrawEllipse(null, Frame, new Point(-EyeX, EyeY), 8.6, 8.6);
            dc.DrawEllipse(null, Frame, new Point(EyeX, EyeY), 8.6, 8.6);
            dc.DrawLine(Frame, new Point(-2.4, EyeY - 1), new Point(2.4, EyeY - 1));
        }

        if (face.Sweat)
        {
            dc.PushTransform(new TranslateTransform(23, -44));
            dc.DrawGeometry(Sweat, Outline, SweatDrop);
            dc.Pop();
        }

        dc.Pop();
        dc.Pop();
    }

    private static void DrawEye(DrawingContext dc, Point c, ExpressionPreset face, double lid, bool left)
    {
        var rx = EyeRx * face.Pupil;
        var ry = EyeRy * face.Pupil;
        switch (face.Eyes)
        {
            case EyeStyle.Closed:
                ClosedEye(dc, c, happy: face.Smile >= 0.9);
                return;
            case EyeStyle.Spiral:
                dc.DrawEllipse(Highlight, Outline, c, rx, ry);
                dc.PushTransform(new TranslateTransform(c.X, c.Y));
                dc.DrawGeometry(null, SpiralPen, SpiralShape);
                dc.Pop();
                return;
            case EyeStyle.Heart:
                var heart = new Matrix();
                heart.Scale(1.25, 1.25);
                heart.Translate(c.X, c.Y + 0.5);
                dc.PushTransform(new MatrixTransform(heart));
                dc.DrawGeometry(Coral, Ink, Heart);
                dc.Pop();
                return;
            default:
                break;
        }

        if (lid >= 0.92)
        {
            ClosedEye(dc, c, happy: false);
            return;
        }

        dc.DrawEllipse(Eye, null, c, rx, ry);
        if (face.Eyes == EyeStyle.Sparkle)
        {
            dc.PushTransform(new TranslateTransform(c.X + 1.6, c.Y - 2.4));
            dc.DrawGeometry(Highlight, null, Star);
            dc.Pop();
        }
        else
        {
            dc.DrawEllipse(Highlight, null, new Point(c.X + (left ? 1.8 : 2.2), c.Y - 2.6), 2.2, 2.2);
        }

        dc.DrawEllipse(Highlight, null, new Point(c.X - 1.8, c.Y + 2.6), 1, 1);

        if (lid > 0.02)
        {
            // The upper lid is body-coloured skin sliding down over the eye.
            var top = c.Y - ry - 0.5;
            dc.PushClip(new EllipseGeometry(c, rx + 0.6, ry + 0.6));
            dc.DrawRectangle(Body, null, new Rect(c.X - rx - 1, top, (rx * 2) + 2, ((ry * 2) + 1) * lid));
            dc.Pop();
            dc.DrawLine(Ink, new Point(c.X - rx + 0.8, top + (((ry * 2) + 1) * lid)), new Point(c.X + rx - 0.8, top + (((ry * 2) + 1) * lid)));
        }
    }

    private static void ClosedEye(DrawingContext dc, Point c, bool happy)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(c.X - 5, c.Y + (happy ? 1.5 : 0)), false, false);
            s.QuadraticBezierTo(new Point(c.X, c.Y + (happy ? -4.5 : 3.5)), new Point(c.X + 5, c.Y + (happy ? 1.5 : 0)), true, true);
        }

        g.Freeze();
        dc.DrawGeometry(null, Ink, g);
    }

    private static void DrawBrows(DrawingContext dc, ExpressionPreset face)
    {
        var y = EyeY - 11 - face.BrowRaise;
        // BrowTilt raises the inner ends (worried, curious); negative lowers them (focused).
        dc.DrawLine(Brow, new Point(-EyeX - 4, y + (face.BrowTilt * 0.3)), new Point(-EyeX + 3.5, y - face.BrowTilt));
        dc.DrawLine(Brow, new Point(EyeX - 3.5, y - face.BrowTilt), new Point(EyeX + 4, y + (face.BrowTilt * 0.3)));
    }

    private static void DrawMouth(DrawingContext dc, ExpressionPreset face)
    {
        const double y = -17.5;
        var half = 4 + (Math.Max(0, face.Smile) * 1.5);
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            if (face.MouthOpen < 0.05)
            {
                s.BeginFigure(new Point(-half, y), false, false);
                s.QuadraticBezierTo(new Point(0, y + (face.Smile * 5)), new Point(half, y), true, true);
            }
            else
            {
                s.BeginFigure(new Point(-half, y), true, true);
                s.QuadraticBezierTo(new Point(0, y + (face.Smile * 2)), new Point(half, y), true, true);
                s.QuadraticBezierTo(new Point(0, y + (Math.Max(0, face.Smile) * 4) + (face.MouthOpen * 7) + 1), new Point(-half, y), true, true);
            }
        }

        g.Freeze();
        dc.DrawGeometry(face.MouthOpen < 0.05 ? null : MouthInside, Ink, g);
    }

    private static StreamGeometry BuildSpiral()
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(0, 0), false, false);
            for (var a = 0.3; a <= Math.PI * 5; a += 0.25)
            {
                var r = a / (Math.PI * 5) * 5.2;
                s.LineTo(new Point(Math.Cos(a) * r, Math.Sin(a) * r), true, true);
            }
        }

        return g;
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static SolidColorBrush Frozen(Color color) => Freeze(new SolidColorBrush(color));

    private static Pen FrozenPen(Color color, double thickness) =>
        Freeze(new Pen(Frozen(color), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
}
