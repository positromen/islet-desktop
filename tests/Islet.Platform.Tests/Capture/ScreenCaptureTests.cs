using Islet.Core.Capture;
using Islet.Core.Island;
using Islet.Platform.Capture;

namespace Islet.Platform.Tests.Capture;

public sealed class ScreenCaptureTests
{
    [Fact]
    public void A_region_captures_at_its_physical_size_and_is_opaque()
    {
        var image = ScreenCapture.Region(new PixelRect(0, 0, 120, 80));
        (image.Width, image.Height, image.Bgra.Length).ShouldBe((120, 80, 120 * 80 * 4));
        image.Bgra.Where((_, i) => i % 4 == 3).ShouldAllBe(a => a == 0xFF);
    }

    [Fact]
    public void The_virtual_screen_covers_the_primary_monitor()
    {
        var screen = ScreenCapture.VirtualScreen();
        (screen.Width > 0 && screen.Height > 0).ShouldBeTrue();
        (screen.Left <= 0 && screen.Top <= 0).ShouldBeTrue();
    }

    [Fact]
    public void A_crop_keeps_the_pixels_it_covers()
    {
        var pixels = new byte[4 * 3 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(i / 4); // blue channel numbers each pixel
            pixels[i + 3] = 0xFF;
        }

        var crop = new CapturedImage(4, 3, pixels).Crop(new PixelRect(1, 1, 3, 3));
        (crop.Width, crop.Height).ShouldBe((2, 2));
        crop.HexAt(0, 0).ShouldBe("#000005");
        crop.HexAt(1, 1).ShouldBe("#00000A");
    }

    [Fact]
    public void Screenshot_names_never_overwrite()
    {
        var at = new DateTimeOffset(2026, 11, 4, 9, 30, 5, TimeSpan.Zero);
        var taken = new HashSet<string>();
        var first = CaptureFiles.NameFor(at, taken.Contains);
        taken.Add(first);
        var second = CaptureFiles.NameFor(at, taken.Contains);
        first.ShouldEndWith(".png");
        second.ShouldBe(first.Replace(".png", " (2).png", StringComparison.Ordinal));
    }
}
