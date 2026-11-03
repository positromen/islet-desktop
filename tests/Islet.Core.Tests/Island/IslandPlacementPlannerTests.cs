using Islet.Core.Island;

namespace Islet.Core.Tests.Island;

public class IslandPlacementPlannerTests
{
    private static readonly DisplayInfo Laptop = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1080), new(0, 0, 1920, 1032), 1.25, IsPrimary: true);
    private static readonly DisplayInfo External = new(@"\\.\DISPLAY2", new(1920, -200, 4480, 1240), new(1920, -200, 4480, 1192), 1.5, IsPrimary: false);
    private static readonly DisplayInfo[] Both = [External, Laptop];

    [Fact]
    public void Main_display_by_default()
    {
        IslandPlacementPlanner.DisplaysFor(new IslandSettings(), Both, null).ShouldBe([Laptop]);
    }

    [Fact]
    public void All_displays_gets_one_each()
    {
        var settings = new IslandSettings { Placement = IslandPlacement.AllDisplays };

        IslandPlacementPlanner.DisplaysFor(settings, Both, null).Count.ShouldBe(2);
    }

    [Fact]
    public void Chosen_display_falls_back_to_main_when_unplugged()
    {
        var settings = new IslandSettings { Placement = IslandPlacement.ChosenDisplay, ChosenDisplay = @"\\.\DISPLAY2" };

        IslandPlacementPlanner.DisplaysFor(settings, Both, null).ShouldBe([External]);
        IslandPlacementPlanner.DisplaysFor(settings, [Laptop], null).ShouldBe([Laptop]);
    }

    [Fact]
    public void Follow_active_window_uses_that_display()
    {
        var settings = new IslandSettings { Placement = IslandPlacement.FollowActiveWindow };

        IslandPlacementPlanner.DisplaysFor(settings, Both, @"\\.\DISPLAY2").ShouldBe([External]);
        IslandPlacementPlanner.DisplaysFor(settings, Both, "gone").ShouldBe([Laptop]);
    }

    [Fact]
    public void No_displays_means_no_islands()
    {
        IslandPlacementPlanner.DisplaysFor(new IslandSettings(), [], null).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(IslandEdge.Top, 0.5, 520, 0)]
    [InlineData(IslandEdge.Top, 0.0, 0, 0)]
    [InlineData(IslandEdge.Top, 1.0, 1040, 0)]
    [InlineData(IslandEdge.Left, 0.5, 0, 304)]
    [InlineData(IslandEdge.Right, 0.5, 1448, 304)]
    public void Window_origin_per_edge(IslandEdge edge, double along, int x, int y)
    {
        var (w, h) = edge == IslandEdge.Top ? (880, 473) : (472, 472);

        IslandPlacementPlanner.WindowOrigin(edge, Laptop.Bounds, w, h, along).ShouldBe((x, y));
    }

    [Fact]
    public void Origin_respects_negative_display_coordinates()
    {
        IslandPlacementPlanner.WindowOrigin(IslandEdge.Top, External.Bounds, 1000, 500, 0.5).ShouldBe((1920 + 780, -200));
    }

    [Fact]
    public void Along_is_the_inverse_of_origin_and_clamped()
    {
        var along = IslandPlacementPlanner.AlongFor(IslandEdge.Top, Laptop.Bounds, 880, 473, 960, 10);
        along.ShouldBe(0.5, tolerance: 0.001);

        IslandPlacementPlanner.AlongFor(IslandEdge.Top, Laptop.Bounds, 880, 473, -500, 10).ShouldBe(0);
        IslandPlacementPlanner.AlongFor(IslandEdge.Right, Laptop.Bounds, 472, 472, 1900, 5000).ShouldBe(1);
    }
}
