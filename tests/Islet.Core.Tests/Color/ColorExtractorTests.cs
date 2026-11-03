using Islet.Core.Color;

namespace Islet.Core.Tests.Color;

public class ColorExtractorTests
{
    private static readonly Rgb Black = new(0, 0, 0);
    private static readonly Rgb White = new(255, 255, 255);

    private static List<Rgb> Image(params (Rgb Color, int Count)[] parts) =>
        [.. parts.SelectMany(p => Enumerable.Repeat(p.Color, p.Count))];

    [Fact]
    public void OkLab_round_trips_srgb()
    {
        foreach (var c in new[] { new Rgb(47, 211, 192), new Rgb(255, 0, 0), new Rgb(12, 34, 56), White, Black })
        {
            var back = OkLab.From(c).ToRgb();
            Math.Abs(back.R - c.R).ShouldBeLessThanOrEqualTo(1);
            Math.Abs(back.G - c.G).ShouldBeLessThanOrEqualTo(1);
            Math.Abs(back.B - c.B).ShouldBeLessThanOrEqualTo(1);
        }
    }

    [Fact]
    public void Contrast_matches_wcag()
    {
        Rgb.Contrast(White, Black).ShouldBe(21, tolerance: 0.01);
        Rgb.Contrast(new Rgb(47, 211, 192), Black).ShouldBe(11.2, tolerance: 0.1);
    }

    [Fact]
    public void Picks_the_vibrant_colour_over_a_bigger_grey_area()
    {
        var pixels = Image((new Rgb(90, 90, 95), 700), (new Rgb(20, 20, 20), 200), (new Rgb(230, 40, 60), 124));

        var accent = ColorExtractor.Accent(pixels, Black).ShouldNotBeNull();

        accent.R.ShouldBeGreaterThan((byte)180);
        accent.G.ShouldBeLessThan((byte)110);
    }

    [Fact]
    public void A_grey_image_has_no_accent()
    {
        var pixels = Image((new Rgb(120, 120, 120), 500), (new Rgb(30, 30, 30), 524));

        ColorExtractor.Accent(pixels, Black).ShouldBeNull();
    }

    [Fact]
    public void Dark_accent_is_lightened_until_it_reads_on_black()
    {
        var pixels = Image((new Rgb(20, 10, 90), 1024));

        var accent = ColorExtractor.Accent(pixels, Black).ShouldNotBeNull();

        Rgb.Contrast(accent, Black).ShouldBeGreaterThanOrEqualTo(ColorExtractor.MinContrast);
    }

    [Fact]
    public void Light_accent_is_darkened_on_a_white_surface()
    {
        var accent = ColorExtractor.Guard(OkLab.From(new Rgb(180, 240, 200)), White);

        Rgb.Contrast(accent, White).ShouldBeGreaterThanOrEqualTo(ColorExtractor.MinContrast);
    }

    [Fact]
    public void Empty_image_has_no_accent()
    {
        ColorExtractor.Accent([], Black).ShouldBeNull();
    }
}
