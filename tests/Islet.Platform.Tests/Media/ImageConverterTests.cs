using ImageMagick;
using Islet.Platform.Media;

namespace Islet.Platform.Tests.Media;

public sealed class ImageConverterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("islet-convert-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("PNG")]
    [InlineData("JPG")]
    [InlineData("WebP")]
    [InlineData("AVIF")]
    public void A_png_converts_and_decodes_back_at_its_size(string name)
    {
        var source = Sample("picture.png", 120, 80);
        var target = ImageConverter.Targets.Single(t => t.Name == name);

        var output = ImageConverter.Convert(Path.Combine(_folder, source), target);

        Path.GetExtension(output).ShouldBe(target.Extension);
        using var back = new MagickImage(output);
        back.Format.ShouldBe(target.Format);
        (back.Width, back.Height).ShouldBe((120u, 80u));
    }

    [Fact]
    public void Webp_from_png_is_smaller_and_keeps_its_colours()
    {
        var source = Path.Combine(_folder, Sample("photo.png", 300, 200));
        var output = ImageConverter.Convert(source, ImageConverter.Targets.Single(t => t.Name == "WebP"));
        new FileInfo(output).Length.ShouldBeLessThan(new FileInfo(source).Length);
        using var original = new MagickImage(source);
        using var webp = new MagickImage(output);
        original.Compare(webp, ErrorMetric.RootMeanSquared).ShouldBeLessThan(0.05);
    }

    [Fact]
    public void Ico_is_capped_at_256_and_jpg_flattens_transparency_onto_white()
    {
        var big = Path.Combine(_folder, Sample("big.png", 600, 300));
        using (var icon = new MagickImage(ImageConverter.Convert(big, ImageConverter.Targets.Single(t => t.Name == "ICO"))))
        {
            Math.Max(icon.Width, icon.Height).ShouldBeLessThanOrEqualTo(256u);
        }

        var clear = Path.Combine(_folder, "clear.png");
        using (var transparent = new MagickImage(MagickColors.Transparent, 10, 10))
        {
            transparent.Write(clear, MagickFormat.Png);
        }

        using var jpg = new MagickImage(ImageConverter.Convert(clear, ImageConverter.Targets.Single(t => t.Name == "JPG")));
        var pixel = jpg.GetPixels().GetPixel(5, 5).ToColor()!;
        (pixel.R, pixel.G, pixel.B).ShouldBe(((byte)255, (byte)255, (byte)255));
    }

    [Fact]
    public void An_existing_file_is_never_overwritten()
    {
        var source = Path.Combine(_folder, Sample("same.png", 20, 20));
        File.WriteAllText(Path.Combine(_folder, "same.webp"), "the owner's file");
        var output = ImageConverter.Convert(source, ImageConverter.Targets.Single(t => t.Name == "WebP"));
        Path.GetFileName(output).ShouldBe("same (2).webp");
        File.ReadAllText(Path.Combine(_folder, "same.webp")).ShouldBe("the owner's file");
    }

    [Fact]
    public void Only_image_files_are_offered_for_conversion()
    {
        ImageConverter.CanConvert(@"C:\a\photo.HEIC").ShouldBeTrue();
        ImageConverter.CanConvert(@"C:\a\scan.tiff").ShouldBeTrue();
        ImageConverter.CanConvert(@"C:\a\notes.txt").ShouldBeFalse();
        ImageConverter.CanConvert(@"C:\a\folder").ShouldBeFalse();
    }

    // A gradient, so lossy formats have something real to keep.
    private string Sample(string name, uint width, uint height)
    {
        using var image = new MagickImage("gradient:#2fd3c0-#7a3cff", width, height);
        image.Write(Path.Combine(_folder, name), MagickFormat.Png);
        return name;
    }
}
