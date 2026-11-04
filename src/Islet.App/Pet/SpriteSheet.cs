using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Pet;

namespace Islet.App.Pet;

/// <summary>
/// Developer tool (DEBUG, <c>--dev-pet-sheet &lt;png&gt;</c>): every pose of the Shin-chan sprite
/// character drawn by the real <see cref="SpriteVisual"/>, at rest and at the peak of its motion,
/// on one ground line at 150%. Checks size, alignment, motions and the Z and heart effects without
/// touching the desktop (the owner may be playing with the live pet).
/// </summary>
public static class SpriteSheet
{
    private const double Dpi = 120;
    private const double Scale = 1.5;
    private const int Columns = 8;

    public static void Render(string path, string character = SpriteClips.ShinChan)
    {
        var probe = new SpriteVisual(character);
        var clips = Clips(character);
        var cellW = (probe.Box.Width * Scale * 2) + 16;
        var cellH = (probe.Box.Height * Scale) + 26;
        var rows = (int)Math.Ceiling(clips.Count / (double)Columns);
        var sheet = new DrawingVisual();
        var ink = Frozen(Color.FromRgb(0xF3, 0xF5, 0xF7));
        var line = new Pen(Frozen(Color.FromRgb(0xFF, 0x50, 0x50)), 1);
        line.Freeze();
        using (var dc = sheet.RenderOpen())
        {
            dc.DrawRectangle(Frozen(Color.FromRgb(0x2A, 0x2D, 0x33)), null, new Rect(0, 0, Columns * cellW, rows * cellH));
            for (var i = 0; i < clips.Count; i++)
            {
                var x = (i % Columns) * cellW;
                var y = (i / Columns) * cellH;
                var name = clips[i];
                var motion = PoseMotions.For(name);

                // At rest, then at the motion's peak (a jump's top, a shake's lean, a bob's rise).
                var peak = motion.Kind switch
                {
                    MotionKind.Jump => motion.Period * 0.45,
                    MotionKind.Shake or MotionKind.Wiggle => motion.Period * 0.25,
                    MotionKind.Sway => 0,
                    _ => motion.Period * 0.5,
                };
                dc.DrawImage(Frame(character, name, 0.0001), new Rect(x + 4, y + 20, probe.Box.Width * Scale, probe.Box.Height * Scale));
                dc.DrawImage(Frame(character, name, peak == 0 ? 1.2 : peak), new Rect(x + 8 + (probe.Box.Width * Scale), y + 20, probe.Box.Width * Scale, probe.Box.Height * Scale));
                var ground = y + 20 + (probe.Box.Height * Scale) - 6;
                dc.DrawLine(line, new Point(x + 4, ground), new Point(x + cellW - 8, ground));
                dc.DrawText(new FormattedText($"{name}  ({motion.Kind})", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, ink, Dpi / 96), new Point(x + 6, y + 2));
            }
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Columns * cellW * Dpi / 96), (int)Math.Ceiling(rows * cellH * Dpi / 96), Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(sheet);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static List<string> Clips(string character)
    {
        using var json = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/Pets/{character}/pet.json")).Stream;
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        return [.. doc.RootElement.GetProperty("clips").EnumerateObject().Select(c => c.Name).Order(StringComparer.Ordinal)];
    }

    /// <summary>One pose drawn by a fresh SpriteVisual, as the reaction it would be shown as.</summary>
    private static RenderTargetBitmap Frame(string character, string clip, double time)
    {
        var visual = new SpriteVisual(character) { Scale = Scale };
        var size = new Size(visual.Box.Width * Scale, visual.Box.Height * Scale);
        visual.Ground = new Point(size.Width / 2, size.Height - (6 * Scale));
#pragma warning disable CA5394 // a fixed seed keeps the sheet stable between runs
        var pip = new PipAnimator(new Random(3));
#pragma warning restore CA5394
        pip.Tick(0.3);
        var activity = clip switch
        {
            "walk" => PetActivity.Walking,
            "dance" => PetActivity.Dancing,
            _ => PetActivity.Standing,
        };
        visual.Show(pip.Pose with { Time = time }, PipExpression.Neutral, activity, activity == PetActivity.Standing ? clip : null);
        visual.Measure(size);
        visual.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
