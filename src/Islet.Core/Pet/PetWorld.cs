using Islet.Core.Island;

namespace Islet.Core.Pet;

/// <summary>Where Pip can walk on one display, in DIPs: a horizontal line from Left to Right at height Y.</summary>
public readonly record struct PetFloor(string Display, double Left, double Right, double Y)
{
    public double Clamp(double x, double halfWidth) =>
        Right - Left <= 2 * halfWidth ? (Left + Right) / 2 : Math.Clamp(x, Left + halfWidth, Right - halfWidth);
}

/// <summary>
/// PET-02: the floor is the bottom of the display's work area. With the taskbar at the bottom
/// that is the taskbar's top edge, so Pip stands on it and never covers its icons. Secondary
/// taskbars reserve their own work area. With auto-hide (or a taskbar on another edge) Pip stands
/// on the screen's bottom edge.
/// </summary>
public static class PetWorld
{
    public static PetFloor FloorFor(DisplayInfo display)
    {
        ArgumentNullException.ThrowIfNull(display);
        var area = display.WorkArea;
        var s = display.Scale;
        return new PetFloor(display.DeviceName, area.Left / s, area.Right / s, area.Bottom / s);
    }

    /// <summary>The display Pip lives on: the remembered one if it still exists, else the primary.</summary>
    public static DisplayInfo? Home(IReadOnlyList<DisplayInfo> displays, string? remembered)
    {
        ArgumentNullException.ThrowIfNull(displays);
        return displays.FirstOrDefault(d => d.DeviceName == remembered)
            ?? displays.FirstOrDefault(d => d.IsPrimary)
            ?? (displays.Count > 0 ? displays[0] : null);
    }
}

/// <summary>
/// PET-04: shell popups the pet must not cover. It re-asserts topmost when the foreground changes
/// (the taskbar shares the topmost band), except when the new foreground is one of these: the
/// hidden-icons overflow, Start, search, quick settings and the notification centre.
/// </summary>
public static class ShellFlyouts
{
    private static readonly HashSet<string> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow",
        "Shell_InputSwitchTopLevelWindow",
        "ControlCenterWindow",
    };

    public static bool IsFlyout(string? className) => className is not null && Classes.Contains(className);
}

/// <summary>PET-02: walking along a floor at a steady pace; stops at the target or at an edge.</summary>
public sealed class PetWalker
{
    /// <summary>DIPs per second at 100% (about two body widths a second, a stroll).</summary>
    public const double Speed = 34;

    public double X { get; set; }

    public double? Target { get; private set; }

    public int Facing { get; private set; } = 1;

    public bool Walking => Target is not null;

    /// <summary>Speed multiplier (1 = stroll; the walk to the tray hurries).</summary>
    public double Pace { get; set; } = 1;

    public void WalkTo(double x)
    {
        Target = x;
        if (Math.Abs(x - X) > 0.5)
        {
            Facing = x > X ? 1 : -1;
        }
    }

    public void Stop() => Target = null;

    public void Face(int direction) => Facing = direction >= 0 ? 1 : -1;

    /// <summary>Moves toward the target; returns true when it arrived (or hit an edge) this tick.</summary>
    public bool Tick(double seconds, PetFloor floor, double halfWidth, double scale)
    {
        if (Target is not { } target)
        {
            X = floor.Clamp(X, halfWidth);
            return false;
        }

        target = floor.Clamp(target, halfWidth);
        var step = Speed * Pace * scale * Math.Clamp(seconds, 0, 0.25);
        var distance = target - X;
        if (Math.Abs(distance) <= step)
        {
            X = target;
            Target = null;
            return true;
        }

        X += Math.Sign(distance) * step;
        Facing = distance > 0 ? 1 : -1;
        return false;
    }
}
