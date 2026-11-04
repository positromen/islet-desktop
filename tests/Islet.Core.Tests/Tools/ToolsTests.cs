using Islet.Core.Tools;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Islet.Core.Tests.Tools;

public sealed class ToolsTests
{
    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("2 ^ 3 ^ 2", 512)]
    [InlineData("-2 ^ 2", -4)]
    [InlineData("2 ^ -1", 0.5)]
    [InlineData("(-2) ^ 2", 4)]
    [InlineData("10 / 4", 2.5)]
    [InlineData("12 × 3 ÷ 4", 9)]
    [InlineData("50%", 0.5)]
    [InlineData("200 * 15%", 30)]
    [InlineData("sqrt(16) + abs(-3)", 7)]
    [InlineData("2pi", 2 * Math.PI)]
    [InlineData("2(3 + 4)", 14)]
    [InlineData("1,234 + 1", 1235)]
    [InlineData("round(2.5)", 3)]
    [InlineData("log(1000) + ln(e)", 4)]
    public void The_calculator_follows_precedence(string text, double expected)
    {
        Calculator.TryEvaluate(text, out var result, out var error).ShouldBeTrue(error);
        result.ShouldBe(expected, 1e-9);
    }

    [Theory]
    [InlineData("1 / 0")]
    [InlineData("(1 + 2")]
    [InlineData("2 +")]
    [InlineData("hello")]
    [InlineData("System.IO.File.Delete(\"x\")")]
    [InlineData("sqrt(-1)")]
    public void Bad_input_is_an_error_never_code(string text) =>
        Calculator.TryEvaluate(text, out _, out var error).ShouldBeFalse(error);

    [Theory]
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(1.0 / 3, "0.333333333333")]
    [InlineData(1234567.0, "1234567")]
    [InlineData(2e20, "2E+20")]
    public void Results_read_cleanly(double value, string text) => Calculator.Format(value).ShouldBe(text);

    [Theory]
    [InlineData("5 km in mi", 3.10685596, "mi")]
    [InlineData("12 inches to cm", 30.48, "cm")]
    [InlineData("100 F in C", 37.7777778, "°C")]
    [InlineData("0 c to k", 273.15, "K")]
    [InlineData("1 GiB in MB", 1073.741824, "MB")]
    [InlineData("2 cups in ml", 473.176473, "ml")]
    [InlineData("70 kg in lbs", 154.323584, "lb")]
    [InlineData("60 mph in km/h", 96.56064, "km/h")]
    public void Units_convert(string text, double expected, string unit)
    {
        var query = ConversionText.Parse(text)!;
        var (value, name) = Units.Convert(query)!.Value;
        value.ShouldBe(expected, 1e-5);
        name.ShouldBe(unit);
    }

    [Fact]
    public void Mismatched_or_unknown_units_dont_convert()
    {
        Units.Convert(new ConversionQuery(5, "km", "kg")).ShouldBeNull();
        Units.Convert(new ConversionQuery(5, "parsecs", "km")).ShouldBeNull();
        ConversionText.Parse("hello there").ShouldBeNull();
    }

    [Fact]
    public void Currency_converts_through_the_base_and_round_trips_its_cache()
    {
        const string json = """{"amount":1.0,"base":"EUR","date":"2026-11-04","rates":{"INR":97.25,"USD":1.08,"GBP":0.84}}""";
        var rates = CurrencyRates.Parse(json)!;
        rates.Date.ShouldBe(new DateOnly(2026, 11, 4));
        rates.Convert(100, "usd", "inr")!.Value.ShouldBe(100 / 1.08 * 97.25, 1e-9);
        rates.Convert(10, "EUR", "GBP")!.Value.ShouldBe(8.4, 1e-9);
        rates.Convert(1, "usd", "xyz").ShouldBeNull();
        CurrencyRates.Parse(rates.ToJson())!.Rates["INR"].ShouldBe(97.25);
        CurrencyRates.Parse("<html>").ShouldBeNull();
        ConversionText.Parse("100 usd to inr").ShouldBe(new ConversionQuery(100, "usd", "inr"));
    }

    [Theory]
    [InlineData("https://example.com/islet")]
    [InlineData("WIFI:T:WPA;S:Home;P:correct horse;;")]
    [InlineData("Plain text with ünïcödé ✓")]
    public void A_generated_QR_code_decodes_back(string text)
    {
        // An independent decoder (ZXing) stands in for the phone camera.
        var modules = QrCodes.Modules(text);
        const int scale = 4;
        var size = modules.Length * scale;
        var gray = new byte[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                gray[(y * size) + x] = modules[y / scale][x / scale] ? (byte)0 : (byte)255;
            }
        }

        var bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(gray, size, size, RGBLuminanceSource.BitmapFormat.Gray8)));
        var result = new QRCodeReader().decode(bitmap, new Dictionary<DecodeHintType, object> { [DecodeHintType.CHARACTER_SET] = "UTF-8" });
        result.ShouldNotBeNull();
        result.Text.ShouldBe(text);
        QrCodes.Png(text)!.Take(4).ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
    }

    [Fact]
    public void Too_long_text_makes_no_QR_code() => QrCodes.Png(new string('x', QrCodes.MaxLength + 1)).ShouldBeNull();
}
