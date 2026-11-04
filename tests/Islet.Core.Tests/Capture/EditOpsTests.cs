using Islet.Core.Capture;
using Islet.Core.Island;

namespace Islet.Core.Tests.Capture;

public sealed class EditOpsTests
{
    // A gradient, so every pixel differs from its neighbours.
    private static CapturedImage Gradient(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                pixels[i] = (byte)(x * 7);
                pixels[i + 1] = (byte)(y * 5);
                pixels[i + 2] = (byte)((x + y) * 3);
                pixels[i + 3] = 0xFF;
            }
        }

        return new CapturedImage(width, height, pixels);
    }

    [Fact]
    public void Pixelate_leaves_one_colour_per_block_and_nothing_of_the_original()
    {
        var image = Gradient(40, 30);
        var original = (byte[])image.Bgra.Clone();
        Pixelation.Apply(image, new PixelRect(4, 4, 28, 28), block: 8);

        for (var by = 4; by < 28; by += 8)
        {
            for (var bx = 4; bx < 28; bx += 8)
            {
                var colour = image.HexAt(bx, by);
                var changed = false;
                for (var y = by; y < by + 8; y++)
                {
                    for (var x = bx; x < bx + 8; x++)
                    {
                        image.HexAt(x, y).ShouldBe(colour);
                        var i = ((y * 40) + x) * 4;
                        changed |= original[i] != image.Bgra[i] || original[i + 1] != image.Bgra[i + 1];
                    }
                }

                changed.ShouldBeTrue($"block at {bx},{by} kept its original pixels");
            }
        }

        // Outside the area nothing changes.
        image.HexAt(0, 0).ShouldBe(new CapturedImage(40, 30, original).HexAt(0, 0));
        image.HexAt(35, 29).ShouldBe(new CapturedImage(40, 30, original).HexAt(35, 29));
    }

    [Fact]
    public void Pixelate_clamps_to_the_image_and_handles_partial_blocks()
    {
        var image = Gradient(10, 10);
        Pixelation.Apply(image, new PixelRect(-5, -5, 100, 100), block: 4);
        image.HexAt(8, 8).ShouldBe(image.HexAt(9, 9));
        image.HexAt(0, 0).ShouldBe(image.HexAt(3, 3));
    }

    [Fact]
    public void Undo_and_redo_walk_the_edits_and_a_new_edit_clears_redo()
    {
        var history = new EditHistory();
        var arrow = new ArrowOp(new(1, 1), new(9, 9), "#FF4D4F", 4);
        var box = new BoxOp(new PixelRect(0, 0, 5, 5), "#F3F5F7", 3);
        history.Do(arrow);
        history.Do(box);
        history.Undo();
        history.Ops.ShouldBe([arrow]);
        history.CanRedo.ShouldBeTrue();
        history.Redo();
        history.Ops.ShouldBe([arrow, box]);
        history.Undo();
        history.Do(new TextOp(new(2, 2), "hi", "#FFFFFF", 18));
        history.CanRedo.ShouldBeFalse();
    }

    [Fact]
    public void The_latest_crop_wins()
    {
        var history = new EditHistory();
        history.Crop.ShouldBeNull();
        history.Do(new CropOp(new PixelRect(0, 0, 50, 50)));
        history.Do(new CropOp(new PixelRect(10, 10, 30, 30)));
        history.Crop.ShouldBe(new PixelRect(10, 10, 30, 30));
        history.Undo();
        history.Crop.ShouldBe(new PixelRect(0, 0, 50, 50));
    }
}
