using System.Globalization;
using System.Text.RegularExpressions;

namespace Islet.Core.Color;

/// <summary>A picked colour, kept with the time it was picked (the picker's history).</summary>
public readonly record struct PickedColor(Rgb Color, DateTimeOffset At);

/// <summary>
/// TLS-11: one colour in the four forms people paste into code and design tools: #RRGGBB,
/// rgb(r, g, b), hsl(h, s%, l%) and oklch(L% C H) (CSS Color 4). Each one parses back; the
/// round trip stays within half a percent.
/// </summary>
public static partial class ColorFormats
{
    public static string Hex(Rgb c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}");

    public static string RgbText(Rgb c) => string.Create(CultureInfo.InvariantCulture, $"rgb({c.R}, {c.G}, {c.B})");

    public static string HslText(Rgb c)
    {
        var (h, s, l) = ToHsl(c);
        return string.Create(CultureInfo.InvariantCulture, $"hsl({h:0.#}, {s * 100:0.#}%, {l * 100:0.#}%)");
    }

    public static string OklchText(Rgb c)
    {
        var (l, chroma, h) = ToOklch(c);
        return string.Create(CultureInfo.InvariantCulture, $"oklch({l * 100:0.##}% {chroma:0.####} {h:0.##})");
    }

    /// <summary>All four, in the picker's order.</summary>
    public static IReadOnlyList<(string Name, string Text)> All(Rgb c) =>
        [("HEX", Hex(c)), ("RGB", RgbText(c)), ("HSL", HslText(c)), ("OKLCH", OklchText(c))];

    /// <summary>Any of the four forms back to a colour (also "#RGB"); null when it isn't one.</summary>
    public static Rgb? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = text.Trim();
        if (HexPattern().Match(text) is { Success: true } hex)
        {
            var digits = hex.Groups[1].Value;
            if (digits.Length == 3)
            {
                digits = string.Concat(digits.Select(d => $"{d}{d}"));
            }

            var value = int.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        }

        if (FunctionPattern().Match(text) is not { Success: true } call)
        {
            return null;
        }

        var args = call.Groups[2].Value.Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (args.Length < 3 || !args.Take(3).All(a => double.TryParse(a.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
        {
            return null;
        }

        double Arg(int i) => double.Parse(args[i].TrimEnd('%'), CultureInfo.InvariantCulture);
        return call.Groups[1].Value.ToLowerInvariant() switch
        {
            "rgb" or "rgba" => new Rgb(Byte(Arg(0)), Byte(Arg(1)), Byte(Arg(2))),
            "hsl" or "hsla" => FromHsl(Arg(0), Arg(1) / 100, Arg(2) / 100),
            "oklch" => FromOklch(args[0].EndsWith('%') ? Arg(0) / 100 : Arg(0), Arg(1), Arg(2)),
            _ => null,
        };
    }

    public static (double H, double S, double L) ToHsl(Rgb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        var d = max - min;
        if (d < 1e-9)
        {
            return (0, 0, l);
        }

        var s = d / (1 - Math.Abs((2 * l) - 1));
        var h = max == r ? 60 * ((((g - b) / d) % 6) + 6) % 360
            : max == g ? 60 * (((b - r) / d) + 2)
            : 60 * (((r - g) / d) + 4);
        return (h, s, l);
    }

    public static Rgb FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        var c = (1 - Math.Abs((2 * l) - 1)) * s;
        var x = c * (1 - Math.Abs(((h / 60) % 2) - 1));
        var m = l - (c / 2);
        var (r, g, b) = (h / 60) switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new Rgb(Byte((r + m) * 255), Byte((g + m) * 255), Byte((b + m) * 255));
    }

    /// <summary>OKLCH (Björn Ottosson's OKLab in polar form): lightness 0–1, chroma, hue in degrees.</summary>
    public static (double L, double C, double H) ToOklch(Rgb c)
    {
        var (l, a, b) = ToOklab(Linear(c.R), Linear(c.G), Linear(c.B));
        var chroma = Math.Sqrt((a * a) + (b * b));
        var hue = chroma < 1e-6 ? 0 : ((Math.Atan2(b, a) * 180 / Math.PI) + 360) % 360;
        return (l, chroma, hue);
    }

    public static Rgb FromOklch(double l, double chroma, double hue)
    {
        var radians = hue * Math.PI / 180;
        var (r, g, b) = FromOklab(l, chroma * Math.Cos(radians), chroma * Math.Sin(radians));
        return new Rgb(Byte(Gamma(r) * 255), Byte(Gamma(g) * 255), Byte(Gamma(b) * 255));
    }

    private static (double L, double A, double B) ToOklab(double r, double g, double b)
    {
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
        return ((0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s),
                (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s),
                (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
    }

    private static (double R, double G, double B) FromOklab(double l, double a, double b)
    {
        var l3 = Math.Pow(l + (0.3963377774 * a) + (0.2158037573 * b), 3);
        var m3 = Math.Pow(l - (0.1055613458 * a) - (0.0638541728 * b), 3);
        var s3 = Math.Pow(l - (0.0894841775 * a) - (1.2914855480 * b), 3);
        return ((4.0767416621 * l3) - (3.3077115913 * m3) + (0.2309699292 * s3),
                (-1.2684380046 * l3) + (2.6097574011 * m3) - (0.3413193965 * s3),
                (-0.0041960863 * l3) - (0.7034186147 * m3) + (1.7076147010 * s3));
    }

    private static double Linear(byte channel)
    {
        var v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double Gamma(double v)
    {
        v = Math.Clamp(v, 0, 1);
        return v <= 0.0031308 ? v * 12.92 : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055;
    }

    private static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    [GeneratedRegex(@"^#?([0-9a-fA-F]{6}|[0-9a-fA-F]{3})$")]
    private static partial Regex HexPattern();

    [GeneratedRegex(@"^(rgba?|hsla?|oklch)\s*\(\s*([^)]*)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex FunctionPattern();
}
