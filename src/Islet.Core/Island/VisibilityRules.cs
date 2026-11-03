namespace Islet.Core.Island;

/// <summary>What Windows reports about the foreground window (filled in by Islet.Platform).</summary>
public sealed record ForegroundInfo(
    string? Display,
    PixelRect WindowRect,
    PixelRect DisplayBounds,
    string ClassName,
    bool IsMaximized,
    bool IsMinimized,
    bool IsOwnWindow,
    bool ShellReportsFullscreen);

public enum IslandSuppression
{
    None,

    /// <summary>A maximized window: show the Minimal style (ISL-08).</summary>
    Compact,

    /// <summary>A fullscreen app or game: hide (ISL-07).</summary>
    Hidden,
}

/// <summary>ISL-07 / ISL-08 rules, per display. Pure logic, unit-tested.</summary>
public static class VisibilityRules
{
    // The desktop and taskbars cover the screen but aren't "fullscreen apps".
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
    };

    public static bool IsFullscreen(ForegroundInfo fg)
    {
        ArgumentNullException.ThrowIfNull(fg);
        if (fg.IsOwnWindow || fg.IsMinimized || ShellClasses.Contains(fg.ClassName))
        {
            return false;
        }

        return fg.ShellReportsFullscreen || fg.WindowRect.Contains(fg.DisplayBounds);
    }

    /// <summary>What the island on <paramref name="display"/> should do while <paramref name="fg"/> is in front.</summary>
    public static IslandSuppression For(string display, ForegroundInfo? fg, IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (fg is null || fg.Display != display)
        {
            return IslandSuppression.None;
        }

        if (settings.HideInFullscreen && IsFullscreen(fg))
        {
            return IslandSuppression.Hidden;
        }

        return settings.MinimalWhenMaximized && fg.IsMaximized && !fg.IsOwnWindow && !ShellClasses.Contains(fg.ClassName)
            ? IslandSuppression.Compact
            : IslandSuppression.None;
    }
}
