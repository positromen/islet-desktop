using Islet.Core.Island;

namespace Islet.Core.Tests.Island;

public sealed class IslandTabsTests
{
    [Fact]
    public void Without_a_saved_order_the_tabs_keep_their_default_order()
    {
        IslandTabs.Ordered(null).Select(t => t.Id).ShouldBe(["music", "agents", "controls", "status", "pet", "calendar", "tools", "shelf"]);
    }

    [Fact]
    public void Saved_ids_come_first_and_the_rest_follow_in_default_order()
    {
        IslandTabs.Ordered(["tools", "agents"]).Select(t => t.Id).ShouldBe(["tools", "agents", "music", "controls", "status", "pet", "calendar", "shelf"]);
    }

    [Fact]
    public void Moving_swaps_with_the_neighbour_and_stops_at_the_ends()
    {
        IslandTabs.Move(null, "tools", -1).Take(7).Last().ShouldBe("calendar");
        IslandTabs.Move(null, "tools", -1)[5].ShouldBe("tools");
        IslandTabs.Move(null, "music", -1)[0].ShouldBe("music");
        IslandTabs.Move(null, "shelf", +1)[^1].ShouldBe("shelf");
        IslandTabs.Move(null, "unknown", +1).Count.ShouldBe(8);
    }

    [Fact]
    public void Hiding_never_leaves_the_island_empty()
    {
        var hidden = new List<string>();
        foreach (var tab in IslandTabs.Known)
        {
            hidden = IslandTabs.SetVisible(hidden, tab.Id, visible: false);
        }

        hidden.Count.ShouldBe(IslandTabs.Known.Count - 1);
        IslandTabs.SetVisible(hidden, "music", visible: true).ShouldNotContain("music");
    }

    [Fact]
    public void Rank_puts_saved_ids_first_and_unknown_ids_after_in_their_own_order()
    {
        IslandTabs.Rank(["shelf", "music"], "shelf", 7).ShouldBe(0);
        IslandTabs.Rank(["shelf", "music"], "music", 1).ShouldBe(1);
        IslandTabs.Rank(["shelf", "music"], "agents", 2).ShouldBe(1002);
        IslandTabs.Rank(null, "agents", 2).ShouldBe(1002);
    }
}
