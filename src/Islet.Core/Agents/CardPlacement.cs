using Islet.Core.Island;

namespace Islet.Core.Agents;

/// <summary>
/// Where a decision card goes, in DIPs: <see cref="EdgeGap"/> in from the work area beside the
/// island's edge, or just past the island when its shape reaches further (expanded).
/// </summary>
public static class CardPlacement
{
    public const double CardWidth = 440;
    public const double EdgeGap = 64;
    public const double IslandGap = 12;
    public const double SideTop = 120;

    /// <summary>The card's top-left; extent is how far the island's target shape reaches from its edge, in DIPs.</summary>
    public static (double Left, double Top) For(DisplayInfo display, IslandEdge edge, double extent)
    {
        ArgumentNullException.ThrowIfNull(display);
        var area = display.WorkArea;
        var bounds = display.Bounds;
        var scale = display.Scale;
        return edge switch
        {
            IslandEdge.Left => (Math.Max((area.Left / scale) + EdgeGap, (bounds.Left / scale) + extent + IslandGap), (area.Top / scale) + SideTop),
            IslandEdge.Right => (Math.Min((area.Right / scale) - EdgeGap, (bounds.Right / scale) - extent - IslandGap) - CardWidth, (area.Top / scale) + SideTop),
            _ => (((area.Left + area.Right) / 2.0 / scale) - (CardWidth / 2), Math.Max((area.Top / scale) + EdgeGap, (bounds.Top / scale) + extent + IslandGap)),
        };
    }
}
