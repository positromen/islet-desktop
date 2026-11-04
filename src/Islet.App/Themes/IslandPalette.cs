using System.Windows.Media;
using Islet.Core.Island;
using Islet.Platform.Displays;

namespace Islet.App.Themes;

/// <summary>DESIGN.md §2.1 tokens resolved for the current theme, style and accent. Brushes are frozen.</summary>
public sealed record IslandPalette(
    bool IsLight,
    Color Surface,
    Brush Raised,
    Brush Stroke,
    Brush TextPrimary,
    Brush TextSecondary,
    Color Accent)
{
    public static readonly Color Lagoon = Color.FromRgb(0x2F, 0xD3, 0xC0);

    /// <summary>
    /// The default accent since the colour refresh: the prototype's monochrome, a near-white
    /// selection with black text on the dark island (near-black with white text on a light one).
    /// </summary>
    public static readonly Color Mono = Color.FromRgb(0xF3, 0xF5, 0xF7);

    private static readonly Color MonoOnLight = Color.FromRgb(0x11, 0x13, 0x18);

    /// <summary>Text and glyphs drawn on the accent (a selected tab, an "on" tile, a Start button).</summary>
    public Brush OnAccent { get; } = Luminance(Accent) > 0.5 ? Brushes.Black : Brushes.White;

    /// <summary>
    /// Whether two palettes draw the same (records compare brushes by reference, and each resolve
    /// makes new ones). Re-applying the same look must not rebuild views: that drops keyboard focus.
    /// </summary>
    public bool SameLook(IslandPalette? other) =>
        other is not null && IsLight == other.IsLight && Surface == other.Surface && Accent == other.Accent
        && SameColour(Raised, other.Raised) && SameColour(Stroke, other.Stroke)
        && SameColour(TextPrimary, other.TextPrimary) && SameColour(TextSecondary, other.TextSecondary);

    private static bool SameColour(Brush a, Brush b) =>
        ReferenceEquals(a, b) || (a is SolidColorBrush x && b is SolidColorBrush y && x.Color == y.Color && x.Opacity == y.Opacity);

    private static double Luminance(Color c) => ((0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B)) / 255;

    public static IslandPalette Resolve(IslandSettings settings, Color accent)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var light = settings.Theme switch
        {
            ThemeMode.Light => true,
            ThemeMode.Dark => false,
            _ => Displays.AppsUseLightTheme(),
        };

        // The notch reads as hardware: always true black, in either theme.
        var useLight = light && settings.Style != IslandStyle.Notch;
        return useLight
            ? new IslandPalette(true, Colors.White, Frozen(0xEE, 0xF0, 0xF3), Frozen(0, 0, 0, 0x14), Frozen(0x11, 0x13, 0x18), Frozen(0x5B, 0x62, 0x70), accent == Mono ? MonoOnLight : accent)
            : new IslandPalette(false, Colors.Black, Frozen(0x16, 0x18, 0x1D), Frozen(0xFF, 0xFF, 0xFF, 0x14), Frozen(0xF3, 0xF5, 0xF7), Frozen(0x8D, 0x95, 0xA3), accent);
    }

    public static Color ParseColor(string? hex, Color fallback)
    {
        try
        {
            return hex is null ? fallback : (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (FormatException)
        {
            return fallback;
        }
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b, byte a = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
