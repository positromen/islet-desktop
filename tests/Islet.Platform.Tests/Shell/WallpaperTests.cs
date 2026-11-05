using Islet.Platform.Shell;

namespace Islet.Platform.Tests.Shell;

public sealed class WallpaperTests
{
    [Fact]
    public void Every_attached_display_is_listed_with_its_bounds()
    {
        var monitors = Wallpaper.Monitors();
        monitors.ShouldNotBeEmpty();
        monitors.Select(m => m.Number).ShouldBe(Enumerable.Range(1, monitors.Count));
        monitors.ShouldAllBe(m => m.Bounds.Width > 0 && m.Bounds.Height > 0 && !string.IsNullOrEmpty(m.Id));
    }

    [Fact]
    public void Setting_a_display_to_its_own_wallpaper_round_trips_without_a_visible_change()
    {
        var first = Wallpaper.Monitors()[0];
        var current = first.Current ?? string.Empty;
        if (!File.Exists(current))
        {
            Assert.Skip("Display 1 shows a colour or slideshow, not a picture file.");
        }

        Wallpaper.Set(first.Id, current).ShouldBeTrue();
        Wallpaper.Monitors()[0].Current.ShouldBe(current, StringCompareShould.IgnoreCase);
    }

    [Fact]
    public void A_missing_file_is_refused_without_touching_the_wallpaper()
    {
        var before = Wallpaper.Monitors().Select(m => m.Current).ToList();
        Wallpaper.Set(null, @"C:\no\such\picture.jpg").ShouldBeFalse();
        Wallpaper.Monitors().Select(m => m.Current).ShouldBe(before);
    }
}
