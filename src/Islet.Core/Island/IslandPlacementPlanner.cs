namespace Islet.Core.Island;

/// <summary>ISL-04/05/06: which displays get an island, and where each window goes. Pure math.</summary>
public static class IslandPlacementPlanner
{
    /// <summary>
    /// The displays that should show an island. Falls back to the main display when the chosen or
    /// active display is gone, so there's always one.
    /// </summary>
    public static IReadOnlyList<DisplayInfo> DisplaysFor(IslandSettings settings, IReadOnlyList<DisplayInfo> all, string? activeDisplay)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(all);
        if (all.Count == 0)
        {
            return [];
        }

        var main = all.FirstOrDefault(d => d.IsPrimary) ?? all[0];
        return settings.Placement switch
        {
            IslandPlacement.AllDisplays => all,
            IslandPlacement.ChosenDisplay => [all.FirstOrDefault(d => d.DeviceName == settings.ChosenDisplay) ?? main],
            IslandPlacement.FollowActiveWindow => [all.FirstOrDefault(d => d.DeviceName == activeDisplay) ?? main],
            _ => [main],
        };
    }

    /// <summary>
    /// Top-left of the island window in physical pixels. <paramref name="along"/> 0–1 slides the
    /// window along the docked edge (0.5 = centred); the window always stays on the display.
    /// </summary>
    public static (int X, int Y) WindowOrigin(IslandEdge edge, PixelRect bounds, int widthPx, int heightPx, double along)
    {
        var t = Math.Clamp(double.IsFinite(along) ? along : 0.5, 0, 1);
        return edge switch
        {
            IslandEdge.Left => (bounds.Left, bounds.Top + (int)Math.Round(Math.Max(0, bounds.Height - heightPx) * t)),
            IslandEdge.Right => (bounds.Right - widthPx, bounds.Top + (int)Math.Round(Math.Max(0, bounds.Height - heightPx) * t)),
            _ => (bounds.Left + (int)Math.Round(Math.Max(0, bounds.Width - widthPx) * t), bounds.Top),
        };
    }

    /// <summary>Inverse of <see cref="WindowOrigin"/>: the along-edge fraction for a pointer position (Alt+drag).</summary>
    public static double AlongFor(IslandEdge edge, PixelRect bounds, int widthPx, int heightPx, int pointerX, int pointerY)
    {
        var (start, length, pointer) = edge == IslandEdge.Top
            ? (bounds.Left + (widthPx / 2.0), bounds.Width - widthPx, pointerX)
            : (bounds.Top + (heightPx / 2.0), bounds.Height - heightPx, pointerY);
        return length <= 0 ? 0.5 : Math.Clamp((pointer - start) / length, 0, 1);
    }
}
