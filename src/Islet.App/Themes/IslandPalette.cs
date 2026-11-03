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
            ? new IslandPalette(true, Colors.White, Frozen(0xEE, 0xF0, 0xF3), Frozen(0, 0, 0, 0x14), Frozen(0x11, 0x13, 0x18), Frozen(0x5B, 0x62, 0x70), accent)
            : new IslandPalette(false, Colors.Black, Frozen(0x17, 0x19, 0x1E), Frozen(0xFF, 0xFF, 0xFF, 0x14), Frozen(0xF3, 0xF5, 0xF7), Frozen(0x8D, 0x95, 0xA3), accent);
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
