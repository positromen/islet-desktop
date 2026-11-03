using System.Windows.Controls;
using System.Windows.Media;

namespace Islet.App.Themes;

public static class IslandStyles
{
    // WPF-UI's slider reads these resource keys; the island uses its own accent, not the Windows one (DESIGN.md §2.1).
    private static readonly string[] SliderKeys =
    [
        "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed",
        "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed", "SliderOuterThumbBackground",
    ];

    public static void AccentSlider(Slider slider, Color accent)
    {
        System.ArgumentNullException.ThrowIfNull(slider);
        var brush = new SolidColorBrush(accent);
        brush.Freeze();
        foreach (var key in SliderKeys)
        {
            slider.Resources[key] = brush;
        }

        slider.Foreground = brush;
    }
}
