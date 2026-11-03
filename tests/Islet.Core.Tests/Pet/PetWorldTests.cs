using Islet.Core.Island;
using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PetWorldTests
{
    // 1920×1080 at 125% with a 48 px bottom taskbar: 1536×864 DIPs, floor at 825.6.
    private static readonly DisplayInfo Laptop = new("DISPLAY1", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1032), 1.25, IsPrimary: true);
    private static readonly DisplayInfo External = new("DISPLAY2", new PixelRect(1920, 0, 4480, 1440), new PixelRect(1920, 0, 4480, 1392), 1.0, IsPrimary: false);

    [Fact]
    public void Floor_is_the_taskbar_top_edge()
    {
        var floor = PetWorld.FloorFor(Laptop);
        floor.Y.ShouldBe(1032 / 1.25);
        floor.Left.ShouldBe(0);
        floor.Right.ShouldBe(1536);
    }

    [Fact]
    public void Auto_hidden_taskbar_means_the_screen_bottom()
    {
        var hidden = Laptop with { WorkArea = Laptop.Bounds };
        PetWorld.FloorFor(hidden).Y.ShouldBe(864);
    }

    [Fact]
    public void Second_display_floor_uses_its_own_work_area()
    {
        var floor = PetWorld.FloorFor(External);
        (floor.Left, floor.Right, floor.Y).ShouldBe((1920.0, 4480.0, 1392.0));
    }

    [Fact]
    public void Home_falls_back_to_the_primary_when_the_remembered_display_is_gone()
    {
        PetWorld.Home([Laptop, External], "DISPLAY2").ShouldBe(External);
        PetWorld.Home([Laptop, External], "DISPLAY9").ShouldBe(Laptop);
        PetWorld.Home([], null).ShouldBeNull();
    }

    [Fact]
    public void Walker_walks_end_to_end_and_turns_at_the_edges()
    {
        var floor = PetWorld.FloorFor(Laptop);
        var walker = new PetWalker { X = 700 };
        walker.WalkTo(10_000);
        var arrived = false;
        for (var i = 0; i < 60 * 60 && !arrived; i++)
        {
            arrived = walker.Tick(1.0 / 60, floor, halfWidth: 30, scale: 1);
        }

        arrived.ShouldBeTrue();
        walker.X.ShouldBe(floor.Right - 30);
        walker.Facing.ShouldBe(1);

        walker.WalkTo(-10_000);
        walker.Facing.ShouldBe(-1);
        for (var i = 0; i < 60 * 60 && walker.Walking; i++)
        {
            walker.Tick(1.0 / 60, floor, 30, 1);
        }

        walker.X.ShouldBe(floor.Left + 30);
    }

    [Fact]
    public void Walker_pace_scales_with_pip()
    {
        var floor = PetWorld.FloorFor(Laptop);
        var small = new PetWalker { X = 500 };
        var big = new PetWalker { X = 500 };
        small.WalkTo(1000);
        big.WalkTo(1000);
        small.Tick(0.1, floor, 30, 0.5);
        big.Tick(0.1, floor, 30, 2);
        (big.X - 500).ShouldBe(4 * (small.X - 500), 0.001);
    }

    [Theory]
    [InlineData("TopLevelWindowForOverflowXamlIsland", true)]
    [InlineData("Windows.UI.Core.CoreWindow", true)]
    [InlineData("Shell_TrayWnd", false)]
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData(null, false)]
    public void Shell_popups_are_left_on_top(string? className, bool flyout) =>
        ShellFlyouts.IsFlyout(className).ShouldBe(flyout);
}
