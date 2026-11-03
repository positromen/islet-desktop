using Islet.Core.Island;

namespace Islet.Core.Tests.Island;

public class VisibilityRulesTests
{
    private const string Main = @"\\.\DISPLAY1";
    private static readonly PixelRect Screen = new(0, 0, 1920, 1080);
    private static readonly IslandSettings Defaults = new();

    private static ForegroundInfo Window(PixelRect rect, string cls = "Chrome_WidgetWin_1", bool maximized = false, bool own = false, bool shellFullscreen = false, string display = Main) =>
        new(display, rect, Screen, cls, maximized, false, own, shellFullscreen);

    [Fact]
    public void A_window_covering_the_display_hides_the_island()
    {
        VisibilityRules.For(Main, Window(Screen), Defaults).ShouldBe(IslandSuppression.Hidden);
    }

    [Fact]
    public void Borderless_windows_bigger_than_the_display_count_as_fullscreen()
    {
        VisibilityRules.For(Main, Window(new PixelRect(-8, -8, 1928, 1088)), Defaults).ShouldBe(IslandSuppression.Hidden);
    }

    [Fact]
    public void The_shell_saying_fullscreen_is_enough()
    {
        VisibilityRules.For(Main, Window(new PixelRect(100, 100, 800, 600), shellFullscreen: true), Defaults).ShouldBe(IslandSuppression.Hidden);
    }

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    public void The_desktop_and_taskbar_never_hide_it(string cls)
    {
        VisibilityRules.For(Main, Window(Screen, cls), Defaults).ShouldBe(IslandSuppression.None);
    }

    [Fact]
    public void Only_the_display_with_the_fullscreen_app_is_affected()
    {
        VisibilityRules.For(@"\\.\DISPLAY2", Window(Screen), Defaults).ShouldBe(IslandSuppression.None);
    }

    [Fact]
    public void A_maximized_window_compacts_the_island()
    {
        var maximized = Window(new PixelRect(-8, -8, 1928, 1040), maximized: true);

        VisibilityRules.For(Main, maximized, Defaults).ShouldBe(IslandSuppression.Compact);
    }

    [Fact]
    public void Settings_switch_each_rule_off()
    {
        var off = new IslandSettings { HideInFullscreen = false, MinimalWhenMaximized = false };

        VisibilityRules.For(Main, Window(Screen), off).ShouldBe(IslandSuppression.None);
        VisibilityRules.For(Main, Window(new PixelRect(0, 0, 1920, 1040), maximized: true), off).ShouldBe(IslandSuppression.None);
    }

    [Fact]
    public void Islets_own_windows_are_ignored()
    {
        VisibilityRules.For(Main, Window(Screen, own: true), Defaults).ShouldBe(IslandSuppression.None);
    }

    [Fact]
    public void A_normal_window_changes_nothing()
    {
        VisibilityRules.For(Main, Window(new PixelRect(200, 100, 1200, 800)), Defaults).ShouldBe(IslandSuppression.None);
        VisibilityRules.For(Main, null, Defaults).ShouldBe(IslandSuppression.None);
    }
}
