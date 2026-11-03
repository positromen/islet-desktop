using Islet.Core.Agents;
using Islet.Core.Island;

namespace Islet.Core.Tests.Agents;

public sealed class CardPlacementTests
{
    // 1920×1080 at 125%: 1536×864 DIPs, taskbar at the bottom.
    private static readonly DisplayInfo Display = new("DISPLAY1", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1032), 1.25, IsPrimary: true);

    [Fact]
    public void Top_edge_card_is_centred_below_a_collapsed_island()
    {
        var (left, top) = CardPlacement.For(Display, IslandEdge.Top, extent: 30);
        left.ShouldBe((1536 / 2.0) - (CardPlacement.CardWidth / 2));
        top.ShouldBe(CardPlacement.EdgeGap);
    }

    [Fact]
    public void Top_edge_card_moves_clear_of_an_expanded_island()
    {
        var (_, top) = CardPlacement.For(Display, IslandEdge.Top, extent: 186);
        top.ShouldBe(186 + CardPlacement.IslandGap);
    }

    [Fact]
    public void Side_edge_cards_stay_clear_of_the_island()
    {
        CardPlacement.For(Display, IslandEdge.Left, extent: 30).Left.ShouldBe(CardPlacement.EdgeGap);
        CardPlacement.For(Display, IslandEdge.Left, extent: 366).Left.ShouldBe(366 + CardPlacement.IslandGap);
        CardPlacement.For(Display, IslandEdge.Right, extent: 366).Left.ShouldBe(1536 - 366 - CardPlacement.IslandGap - CardPlacement.CardWidth);
    }

    [Fact]
    public void Works_on_a_second_display_to_the_right()
    {
        var second = new DisplayInfo("DISPLAY2", new PixelRect(1920, 0, 3840, 1080), new PixelRect(1920, 0, 3840, 1040), 1.0, IsPrimary: false);
        var (left, top) = CardPlacement.For(second, IslandEdge.Top, extent: 30);
        left.ShouldBe(2880 - (CardPlacement.CardWidth / 2));
        top.ShouldBe(CardPlacement.EdgeGap);
    }
}
