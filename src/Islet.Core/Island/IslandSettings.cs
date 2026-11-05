namespace Islet.Core.Island;

public enum IslandStyle
{
    Notch,
    Capsule,
    Minimal,
}

public enum IslandEdge
{
    Top,
    Left,
    Right,
}

public enum IslandPlacement
{
    MainDisplay,
    AllDisplays,
    FollowActiveWindow,
    ChosenDisplay,
}

public enum ThemeMode
{
    System,
    Dark,
    Light,
}

public enum AccentSource
{
    /// <summary>Monochrome (#F3F5F7 with black text), the prototype's colours.</summary>
    Default,
    Custom,
    Wallpaper,
    Windows,

    /// <summary>Lagoon teal (#2FD3C0), the default before the colour refresh.</summary>
    Lagoon,
}

/// <summary>Where the owner put the island on one display (ISL-04).</summary>
public sealed record IslandPosition(double AlongEdge = 0.5, double ExpandedWidth = IslandLayout.DefaultExpandedWidth);

/// <summary>Island settings (ISL, CUS). New properties get defaults, so older files load unchanged.</summary>
public sealed record IslandSettings
{
    public const int MinOpacity = 30;
    public const int MaxHoverDelayMs = 1000;
    public const int MinAutoCollapseSeconds = 1;
    public const int MaxAutoCollapseSeconds = 30;

    /// <summary>Ctrl+Alt+I shows and hides it.</summary>
    public bool Visible { get; set; } = true;

    public IslandStyle Style { get; set; } = IslandStyle.Notch;

    public IslandEdge Edge { get; set; } = IslandEdge.Top;

    public IslandPlacement Placement { get; set; } = IslandPlacement.MainDisplay;

    /// <summary>Device name of the chosen display, for <see cref="IslandPlacement.ChosenDisplay"/>.</summary>
    public string? ChosenDisplay { get; set; }

    /// <summary>Surface opacity in percent (30–100); content stays opaque (ISL-11).</summary>
    public int Opacity { get; set; } = 100;

    public int HoverDelayMs { get; set; } = 150;

    public int AutoCollapseSeconds { get; set; } = 3;

    public ThemeMode Theme { get; set; } = ThemeMode.System;

    public AccentSource Accent { get; set; } = AccentSource.Default;

    public string CustomAccent { get; set; } = "#2FD3C0";

    public bool HideInFullscreen { get; set; } = true;

    public bool MinimalWhenMaximized { get; set; } = true;

    /// <summary>ISL-19: AppBar strip so maximized windows stop below the island. Off by default.</summary>
    public bool ReserveSpace { get; set; }

    /// <summary>When opened with the shortcut, take keyboard focus for ←/→, Tab and Esc.</summary>
    public bool TakeFocusWithShortcut { get; set; } = true;

    public string LastMode { get; set; } = "music";

    /// <summary>Module ids that are switched off (CUS-09). Disabled modules aren't loaded.</summary>
    public IReadOnlyList<string> DisabledModules { get; set; } = [];

    /// <summary>CUS-08: the owner's tab order (module ids); ids not listed keep their default place after these.</summary>
    public IReadOnlyList<string> ModuleOrder { get; set; } = [];

    /// <summary>Per-display position, keyed by display device name.</summary>
    public IReadOnlyDictionary<string, IslandPosition> Positions { get; set; } = new Dictionary<string, IslandPosition>();

    public IslandSettings Normalized() => this with
    {
        Opacity = Math.Clamp(Opacity, MinOpacity, 100),
        HoverDelayMs = Math.Clamp(HoverDelayMs, 0, MaxHoverDelayMs),
        AutoCollapseSeconds = Math.Clamp(AutoCollapseSeconds, MinAutoCollapseSeconds, MaxAutoCollapseSeconds),
    };

    // Records compare collections by reference; compare contents so "no change" is detected.
    public bool Equals(IslandSettings? other) =>
        other is not null
        && Visible == other.Visible && Style == other.Style && Edge == other.Edge && Placement == other.Placement
        && ChosenDisplay == other.ChosenDisplay && Opacity == other.Opacity && HoverDelayMs == other.HoverDelayMs
        && AutoCollapseSeconds == other.AutoCollapseSeconds && Theme == other.Theme && Accent == other.Accent
        && string.Equals(CustomAccent, other.CustomAccent, StringComparison.OrdinalIgnoreCase)
        && HideInFullscreen == other.HideInFullscreen && MinimalWhenMaximized == other.MinimalWhenMaximized
        && ReserveSpace == other.ReserveSpace && TakeFocusWithShortcut == other.TakeFocusWithShortcut
        && LastMode == other.LastMode
        && DisabledModules.SequenceEqual(other.DisabledModules)
        && ModuleOrder.SequenceEqual(other.ModuleOrder)
        && Positions.Count == other.Positions.Count
        && Positions.All(p => other.Positions.TryGetValue(p.Key, out var o) && o == p.Value);

    public override int GetHashCode() => HashCode.Combine(Style, Edge, Opacity, Theme, Accent, LastMode);
}
