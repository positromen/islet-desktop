namespace Islet.Core.Island;

public enum IslandState
{
    Hidden,
    Collapsed,
    Peek,
    Expanded,
}

/// <summary>
/// The shape the island springs toward, in edge-relative DIPs: <see cref="Along"/> runs along
/// the docked edge, <see cref="Across"/> away from it, <see cref="Gap"/> is the distance from the edge.
/// </summary>
public readonly record struct ShapeTarget(double Along, double Across, double CornerRadius, double Gap, double EarRadius, double Opacity);

/// <summary>Geometry from DESIGN.md §3. Pure math, unit-tested.</summary>
public static class IslandLayout
{
    public const double DefaultExpandedWidth = 420;
    public const double MinExpandedWidth = 360;
    public const double MaxExpandedWidth = 640;
    public const double MinExpandedHeight = 160;
    public const double MaxExpandedHeight = 340;
    public const double ExpandedCornerRadius = 26;
    public const double NotchEar = 8;
    public const double CapsuleGap = 6;
    public const double MinimalGap = 4;
    public const double SideExpandedWidth = 360;

    /// <summary>Room the window keeps around the biggest shape (glow, overshoot).</summary>
    public const double WindowMargin = 32;

    /// <summary>The window is sized once for the biggest shape so it never resizes per frame.</summary>
    public static (double Along, double Across) WindowSize(IslandEdge edge) => edge == IslandEdge.Top
        ? (MaxExpandedWidth + (2 * WindowMargin), MaxExpandedHeight + CapsuleGap + WindowMargin)
        : (MaxExpandedHeight + 120 + (2 * WindowMargin), SideExpandedWidth + CapsuleGap + WindowMargin);

    public static ShapeTarget For(IslandStyle style, IslandState state, IslandEdge edge, double expandedWidth = DefaultExpandedWidth, double expandedHeight = 180)
    {
        var width = Math.Clamp(expandedWidth, MinExpandedWidth, MaxExpandedWidth);
        var height = Math.Clamp(expandedHeight, MinExpandedHeight, MaxExpandedHeight);
        var notch = style == IslandStyle.Notch;
        var gap = notch ? 0 : CapsuleGap;
        var ear = notch ? NotchEar : 0;

        if (edge != IslandEdge.Top)
        {
            return state switch
            {
                IslandState.Expanded => new(height, SideExpandedWidth, ExpandedCornerRadius, gap, ear, 1),
                IslandState.Peek => new(140, 38, 19, gap, ear, 1),
                IslandState.Hidden => Collapsed(style, edge) with { Opacity = 0 },
                _ => Collapsed(style, edge),
            };
        }

        return state switch
        {
            IslandState.Expanded => new(width, height, ExpandedCornerRadius, gap, ear, 1),
            IslandState.Peek => style == IslandStyle.Notch
                ? new(260, 38, 14, 0, NotchEar, 1)
                : new(280, 42, 21, CapsuleGap, 0, 1),
            IslandState.Hidden => Collapsed(style, edge) with { Opacity = 0 },
            _ => Collapsed(style, edge),
        };
    }

    private static ShapeTarget Collapsed(IslandStyle style, IslandEdge edge) => (style, edge) switch
    {
        (IslandStyle.Notch, IslandEdge.Top) => new(184, 30, 12, 0, NotchEar, 1),
        (IslandStyle.Capsule, IslandEdge.Top) => new(204, 34, 17, CapsuleGap, 0, 1),
        (IslandStyle.Minimal, IslandEdge.Top) => new(56, 5, 2.5, MinimalGap, 0, 1),
        (IslandStyle.Notch, _) => new(120, 30, 12, 0, NotchEar, 1),
        (IslandStyle.Capsule, _) => new(120, 30, 15, CapsuleGap, 0, 1),
        _ => new(56, 5, 2.5, MinimalGap, 0, 1),
    };
}
