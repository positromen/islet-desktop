using System.Windows.Media;

namespace Islet.App.Themes;

/// <summary>
/// The prototype's type: Segoe UI Variable for text, and Islet Icons for glyphs (Material Symbols
/// Rounded, filled, on the Segoe Fluent code points Islet uses; scripts/make-icon-font.py). A glyph
/// the icon font doesn't have falls back to Segoe Fluent.
/// </summary>
public static class IslandFonts
{
    private static readonly Uri Base = new("pack://application:,,,/");

    public static readonly FontFamily Icons = new(Base, "./Assets/Fonts/#Islet Icons, Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>A line of text that may start with a glyph (the island's peek line).</summary>
    public static readonly FontFamily TextWithIcons = new(Base, "Segoe UI Variable Text, ./Assets/Fonts/#Islet Icons, Segoe Fluent Icons, Segoe MDL2 Assets, Segoe UI");
}
