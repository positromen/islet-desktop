using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Pet;

namespace Islet.App.Pet;

/// <summary>
/// Developer tool (DEBUG, <c>--dev-pip-sheet &lt;png&gt;</c>): every expression at 50, 100 and 200%,
/// facing left with a sideways look, and mid-step, rendered at 125% DPI. Checks the art without
/// touching the desktop.
/// </summary>
public static class PipSheet
{
    private const double Cell = 210;
    private const double LabelWidth = 90;
    private const double Dpi = 120;

    private static readonly (string Label, double Scale, int Facing, bool Walk)[] Columns =
    [
        ("50%", 0.5, 1, false),
        ("100%", 1, 1, false),
        ("200%", 2, 1, false),
        ("left, looking", 1, -1, false),
        ("walking", 1, 1, true),
    ];

    public static void Render(string path)
    {
        var expressions = Enum.GetValues<PipExpression>();
        var width = LabelWidth + (Columns.Length * Cell);
        var height = 30 + (expressions.Length * Cell);
        var visual = new DrawingVisual();
        var glow = new SolidColorBrush(Color.FromRgb(0x2F, 0xD3, 0xC0));
        glow.Freeze();
        var ink = new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xF7));
        ink.Freeze();
        var typeface = new Typeface("Segoe UI Variable Text");
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2A, 0x2D, 0x33)), null, new Rect(0, 0, width, height));
            for (var c = 0; c < Columns.Length; c++)
            {
                dc.DrawText(Text(Columns[c].Label, typeface, ink), new Point(LabelWidth + (c * Cell) + 8, 6));
            }

            for (var r = 0; r < expressions.Length; r++)
            {
                var top = 30 + (r * Cell);
                dc.DrawText(Text(expressions[r].ToString(), typeface, ink), new Point(8, top + (Cell / 2)));
                for (var c = 0; c < Columns.Length; c++)
                {
                    var (_, scale, facing, walk) = Columns[c];
#pragma warning disable CA5394 // a fixed seed keeps the sheet stable between runs
                    var pip = new PipAnimator(new Random(3)) { Facing = facing, SproutPulsing = expressions[r] == PipExpression.Focused };
#pragma warning restore CA5394
                    pip.SetExpression(expressions[r]);
                    pip.Tick(0.3);
                    pip.Tick(0.3);
                    if (facing < 0)
                    {
                        pip.Look = (1, 0.4);
                    }

                    if (walk)
                    {
                        pip.Walking = true;
                    }

                    pip.Tick(walk ? 0.1 : 0);
                    var ground = new Point(LabelWidth + (c * Cell) + (Cell / 2), top + Cell - 30);
                    dc.DrawLine(new Pen(Brushes.DimGray, 1), new Point(ground.X - 70, ground.Y), new Point(ground.X + 70, ground.Y));
                    PipVisual.Draw(dc, pip.Pose, ground, scale, glow);
                }
            }
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * Dpi / 96), (int)Math.Ceiling(height * Dpi / 96), Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static FormattedText Text(string text, Typeface typeface, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 13, brush, Dpi / 96);
}
