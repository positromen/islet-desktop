namespace Islet.Core.Color;

/// <summary>An sRGB colour, 0–255 per channel.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>WCAG relative luminance.</summary>
    public double Luminance
    {
        get
        {
            static double Lin(byte c)
            {
                var s = c / 255.0;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * Lin(R)) + (0.7152 * Lin(G)) + (0.0722 * Lin(B));
        }
    }

    public static double Contrast(Rgb a, Rgb b)
    {
        var (l1, l2) = (a.Luminance, b.Luminance);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }
}

/// <summary>OKLab colour (perceptual lightness L 0–1, a/b opponent axes).</summary>
public readonly record struct OkLab(double L, double A, double B)
{
    public double Chroma => Math.Sqrt((A * A) + (B * B));

    public static OkLab From(Rgb c)
    {
        static double Lin(byte v)
        {
            var s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        var (r, g, b) = (Lin(c.R), Lin(c.G), Lin(c.B));
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s2 = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
        return new OkLab(
            (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s2),
            (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s2),
            (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s2));
    }

    public Rgb ToRgb()
    {
        var l = Math.Pow(L + (0.3963377774 * A) + (0.2158037573 * B), 3);
        var m = Math.Pow(L - (0.1055613458 * A) - (0.0638541728 * B), 3);
        var s = Math.Pow(L - (0.0894841775 * A) - (1.2914855480 * B), 3);
        var r = (4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s);
        var g = (-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s);
        var b = (-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s);

        static byte Gamma(double v)
        {
            v = Math.Clamp(v, 0, 1);
            var e = v <= 0.0031308 ? 12.92 * v : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055;
            return (byte)Math.Round(Math.Clamp(e, 0, 1) * 255);
        }

        return new Rgb(Gamma(r), Gamma(g), Gamma(b));
    }
}

/// <summary>
/// SPEC §3.3 colour extractor: a small image (e.g. 32×32) → k-means (k = 5) in OKLab → the most
/// vibrant swatch → contrast guard against the island surface.
/// </summary>
public static class ColorExtractor
{
    public const int Clusters = 5;
    public const double MinContrast = 3.0;

    /// <summary>Picks an accent from RGB pixels; null when the image has no usable colour (all grey).</summary>
    public static Rgb? Accent(IReadOnlyList<Rgb> pixels, Rgb surface)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Count == 0)
        {
            return null;
        }

        var points = pixels.Select(OkLab.From).ToArray();
        var clusters = KMeans(points, Math.Min(Clusters, points.Length));

        // Vibrant = colourful and not tiny: chroma weighted by the square root of its share.
        var best = clusters
            .Where(c => c.Count > 0)
            .OrderByDescending(c => c.Center.Chroma * Math.Sqrt(c.Count / (double)points.Length))
            .First();
        if (best.Center.Chroma < 0.03)
        {
            return null;
        }

        return Guard(best.Center, surface);
    }

    /// <summary>Lightens (dark surface) or darkens (light surface) in OKLab until contrast reaches 3:1.</summary>
    public static Rgb Guard(OkLab color, Rgb surface)
    {
        var darkSurface = surface.Luminance < 0.5;
        var c = color;
        for (var i = 0; i < 40 && Rgb.Contrast(c.ToRgb(), surface) < MinContrast; i++)
        {
            c = c with { L = Math.Clamp(c.L + (darkSurface ? 0.025 : -0.025), 0, 1) };
        }

        return c.ToRgb();
    }

    private static List<(OkLab Center, int Count)> KMeans(OkLab[] points, int k)
    {
        // Deterministic seeds: spread over the lightness-sorted points.
        var sorted = points.OrderBy(p => p.L).ToArray();
        var centers = Enumerable.Range(0, k).Select(i => sorted[(int)((i + 0.5) * sorted.Length / k)]).ToArray();
        var assignment = new int[points.Length];
        for (var iteration = 0; iteration < 12; iteration++)
        {
            var changed = false;
            for (var i = 0; i < points.Length; i++)
            {
                var nearest = 0;
                var bestDistance = double.MaxValue;
                for (var j = 0; j < k; j++)
                {
                    var d = Distance(points[i], centers[j]);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        nearest = j;
                    }
                }

                changed |= assignment[i] != nearest;
                assignment[i] = nearest;
            }

            for (var j = 0; j < k; j++)
            {
                var members = points.Where((_, i) => assignment[i] == j).ToArray();
                if (members.Length > 0)
                {
                    centers[j] = new OkLab(members.Average(p => p.L), members.Average(p => p.A), members.Average(p => p.B));
                }
            }

            if (!changed && iteration > 0)
            {
                break;
            }
        }

        return [.. Enumerable.Range(0, k).Select(j => (centers[j], assignment.Count(a => a == j)))];
    }

    private static double Distance(OkLab a, OkLab b) =>
        ((a.L - b.L) * (a.L - b.L)) + ((a.A - b.A) * (a.A - b.A)) + ((a.B - b.B) * (a.B - b.B));
}
