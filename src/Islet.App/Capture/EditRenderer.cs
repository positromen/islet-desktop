using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.App.Themes;
using Islet.Core.Capture;

namespace Islet.App.Capture;

/// <summary>
/// TLS-09: draws the edits over a screenshot, in order. A pixelate first flattens everything below
/// it and then replaces those pixels, so nothing under a redaction survives in the result.
/// </summary>
public static class EditRenderer
{
    private static readonly Typeface TextFace = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static CapturedImage Render(CapturedImage source, IReadOnlyList<EditOp> ops)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(ops);
        var current = new CapturedImage(source.Width, source.Height, (byte[])source.Bgra.Clone());
        var pending = new List<EditOp>();
        foreach (var op in ops)
        {
            if (op is PixelateOp pixelate)
            {
                current = Flatten(current, pending);
                pending.Clear();
                Pixelation.Apply(current, pixelate.Area, pixelate.Block);
            }
            else if (op is not CropOp)
            {
                pending.Add(op);
            }
        }

        current = Flatten(current, pending);
        return ops.OfType<CropOp>().LastOrDefault() is { } crop ? current.Crop(crop.Area) : current;
    }

    /// <summary>Draws one edit (also the live preview while dragging).</summary>
    public static void Draw(DrawingContext dc, EditOp op)
    {
        ArgumentNullException.ThrowIfNull(dc);
        switch (op)
        {
            case ArrowOp arrow:
                {
                    var pen = Pen(arrow.Color, arrow.Width);
                    var from = new Point(arrow.From.X, arrow.From.Y);
                    var to = new Point(arrow.To.X, arrow.To.Y);
                    var direction = to - from;
                    if (direction.Length < 1)
                    {
                        return;
                    }

                    direction.Normalize();
                    var head = Math.Max(10, arrow.Width * 3.5);
                    var normal = new Vector(-direction.Y, direction.X);
                    var basePoint = to - (direction * head);
                    dc.DrawLine(pen, from, basePoint);
                    var tip = new StreamGeometry();
                    using (var g = tip.Open())
                    {
                        g.BeginFigure(to, true, true);
                        g.LineTo(basePoint + (normal * head * 0.55), true, true);
                        g.LineTo(basePoint - (normal * head * 0.55), true, true);
                    }

                    tip.Freeze();
                    dc.DrawGeometry(Brush(arrow.Color), null, tip);
                    break;
                }

            case BoxOp box:
                dc.DrawRoundedRectangle(null, Pen(box.Color, box.Width), Rect(box.Area), 3, 3);
                break;
            case HighlightOp highlight:
                var marker = new SolidColorBrush(Parse(highlight.Color)) { Opacity = 0.38 };
                marker.Freeze();
                dc.DrawRectangle(marker, null, Rect(highlight.Area));
                break;
            case TextOp text when text.Text.Length > 0:
                {
                    var formatted = new FormattedText(text.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, TextFace, text.Size, Brush(text.Color), 1.0);
                    var outline = formatted.BuildGeometry(new Point(text.At.X, text.At.Y));
                    var halo = new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), Math.Max(2, text.Size / 7)) { LineJoin = PenLineJoin.Round };
                    halo.Freeze();
                    dc.DrawGeometry(null, halo, outline);
                    dc.DrawGeometry(Brush(text.Color), null, outline);
                    break;
                }

            default:
                break;
        }
    }

    private static CapturedImage Flatten(CapturedImage image, List<EditOp> ops)
    {
        if (ops.Count == 0)
        {
            return image;
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(CaptureService.ToBitmap(image), new Rect(0, 0, image.Width, image.Height));
            foreach (var op in ops)
            {
                Draw(dc, op);
            }
        }

        var target = new RenderTargetBitmap(image.Width, image.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var pixels = new byte[image.Width * image.Height * 4];
        new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, image.Stride, 0);
        return new CapturedImage(image.Width, image.Height, pixels);
    }

    private static Rect Rect(Islet.Core.Island.PixelRect r) => new(r.Left, r.Top, r.Width, r.Height);

    private static Color Parse(string hex) => IslandPalette.ParseColor(hex, Colors.Red);

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush(Parse(hex));
        brush.Freeze();
        return brush;
    }

    private static Pen Pen(string hex, double width)
    {
        var pen = new Pen(Brush(hex), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }
}
