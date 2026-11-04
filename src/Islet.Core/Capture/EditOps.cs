using Islet.Core.Island;

namespace Islet.Core.Capture;

public readonly record struct ImagePoint(double X, double Y);

/// <summary>TLS-09: one edit, in image pixels. The editor draws them in order over the screenshot.</summary>
public abstract record EditOp;

/// <summary>Keep only this part (the latest crop wins).</summary>
public sealed record CropOp(PixelRect Area) : EditOp;

public sealed record ArrowOp(ImagePoint From, ImagePoint To, string Color, double Width) : EditOp;

public sealed record BoxOp(PixelRect Area, string Color, double Width) : EditOp;

/// <summary>A translucent marker over an area.</summary>
public sealed record HighlightOp(PixelRect Area, string Color) : EditOp;

public sealed record TextOp(ImagePoint At, string Text, string Color, double Size) : EditOp;

/// <summary>
/// Redaction: the area becomes blocks of their average colour. It changes the pixels themselves,
/// so the saved file holds nothing of what was under it.
/// </summary>
public sealed record PixelateOp(PixelRect Area, int Block) : EditOp;

/// <summary>The edits so far, with undo and redo.</summary>
public sealed class EditHistory
{
    private readonly List<EditOp> _done = [];
    private readonly Stack<EditOp> _undone = new();

    public IReadOnlyList<EditOp> Ops => _done;

    public bool CanUndo => _done.Count > 0;

    public bool CanRedo => _undone.Count > 0;

    /// <summary>The area to keep, if cropped.</summary>
    public PixelRect? Crop => _done.OfType<CropOp>().LastOrDefault()?.Area;

    public void Do(EditOp op)
    {
        ArgumentNullException.ThrowIfNull(op);
        _done.Add(op);
        _undone.Clear();
    }

    public void Undo()
    {
        if (_done.Count > 0)
        {
            _undone.Push(_done[^1]);
            _done.RemoveAt(_done.Count - 1);
        }
    }

    public void Redo()
    {
        if (_undone.Count > 0)
        {
            _done.Add(_undone.Pop());
        }
    }
}

public static class Pixelation
{
    public const int DefaultBlock = 12;

    /// <summary>Replaces <paramref name="area"/> of <paramref name="image"/> with blocks of their average colour, in place.</summary>
    public static void Apply(CapturedImage image, PixelRect area, int block = DefaultBlock)
    {
        ArgumentNullException.ThrowIfNull(image);
        block = Math.Max(2, block);
        var left = Math.Clamp(area.Left, 0, image.Width);
        var top = Math.Clamp(area.Top, 0, image.Height);
        var right = Math.Clamp(area.Right, left, image.Width);
        var bottom = Math.Clamp(area.Bottom, top, image.Height);
        var pixels = image.Bgra;
        for (var by = top; by < bottom; by += block)
        {
            for (var bx = left; bx < right; bx += block)
            {
                var ex = Math.Min(bx + block, right);
                var ey = Math.Min(by + block, bottom);
                long b = 0, g = 0, r = 0, a = 0, n = 0;
                for (var y = by; y < ey; y++)
                {
                    for (var x = bx; x < ex; x++)
                    {
                        var i = (y * image.Stride) + (x * 4);
                        b += pixels[i];
                        g += pixels[i + 1];
                        r += pixels[i + 2];
                        a += pixels[i + 3];
                        n++;
                    }
                }

                for (var y = by; y < ey; y++)
                {
                    for (var x = bx; x < ex; x++)
                    {
                        var i = (y * image.Stride) + (x * 4);
                        pixels[i] = (byte)(b / n);
                        pixels[i + 1] = (byte)(g / n);
                        pixels[i + 2] = (byte)(r / n);
                        pixels[i + 3] = (byte)(a / n);
                    }
                }
            }
        }
    }
}
