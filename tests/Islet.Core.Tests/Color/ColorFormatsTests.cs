using Islet.Core.Color;

namespace Islet.Core.Tests.Color;

public sealed class ColorFormatsTests
{
    [Fact]
    public void Known_colours_print_in_every_form()
    {
        var red = new Rgb(255, 0, 0);
        ColorFormats.Hex(red).ShouldBe("#FF0000");
        ColorFormats.RgbText(red).ShouldBe("rgb(255, 0, 0)");
        ColorFormats.HslText(red).ShouldBe("hsl(0, 100%, 50%)");
        ColorFormats.OklchText(red).ShouldBe("oklch(62.8% 0.2577 29.23)");
        ColorFormats.OklchText(new Rgb(255, 255, 255)).ShouldBe("oklch(100% 0 0)");
        ColorFormats.HslText(new Rgb(0x34, 0xC7, 0x7B)).ShouldBe("hsl(149, 58.6%, 49.2%)");
    }

    // TLS-11: round-trip error below 0.5% (one step of 255 is 0.39%), for every form, across a sweep.
    [Fact]
    public void Every_form_round_trips_within_half_a_percent()
    {
        var worst = 0.0;
        for (var r = 0; r <= 255; r += 15)
        {
            for (var g = 0; g <= 255; g += 15)
            {
                for (var b = 0; b <= 255; b += 15)
                {
                    var colour = new Rgb((byte)r, (byte)g, (byte)b);
                    foreach (var (name, text) in ColorFormats.All(colour))
                    {
                        var back = ColorFormats.Parse(text);
                        back.ShouldNotBeNull($"{name} {text} didn't parse");
                        var error = Math.Max(Math.Abs(back.Value.R - r), Math.Max(Math.Abs(back.Value.G - g), Math.Abs(back.Value.B - b))) / 255.0;
                        worst = Math.Max(worst, error);
                        error.ShouldBeLessThan(0.005, $"{name} {text} came back as {ColorFormats.Hex(back.Value)} for {ColorFormats.Hex(colour)}");
                    }
                }
            }
        }

        worst.ShouldBeLessThan(0.005);
    }

    [Theory]
    [InlineData("#34c77b", 0x34, 0xC7, 0x7B)]
    [InlineData("34C77B", 0x34, 0xC7, 0x7B)]
    [InlineData("#fff", 255, 255, 255)]
    [InlineData("rgb(52 199 123)", 52, 199, 123)]
    [InlineData("rgba(52, 199, 123, 0.5)", 52, 199, 123)]
    [InlineData("hsl(120, 100%, 50%)", 0, 255, 0)]
    [InlineData("oklch(0.628 0.2577 29.23)", 255, 0, 0)]
    public void Pasted_forms_parse(string text, int r, int g, int b) =>
        ColorFormats.Parse(text).ShouldBe(new Rgb((byte)r, (byte)g, (byte)b));

    [Theory]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("rgb(1, 2)")]
    [InlineData("cmyk(1, 2, 3, 4)")]
    [InlineData("hsl(a, b, c)")]
    public void Non_colours_are_null(string text) => ColorFormats.Parse(text).ShouldBeNull();
}
