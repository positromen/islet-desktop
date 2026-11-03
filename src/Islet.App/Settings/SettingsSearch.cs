using Islet.App.Settings.Pages;

namespace Islet.App.Settings;

/// <summary>A search hit: what the owner types, and the page it opens.</summary>
public sealed record SettingsSearchEntry(string Label, Type Page)
{
    // AutoSuggestBox filters and displays items by ToString().
    public override string ToString() => Label;
}

public static class SettingsSearch
{
    public static IReadOnlyList<SettingsSearchEntry> Entries { get; } =
    [
        new("General", typeof(GeneralPage)),
        new("Start with Windows", typeof(GeneralPage)),
        new("Start delay", typeof(GeneralPage)),
        new("Island", typeof(IslandPage)),
        new("Style: notch, capsule, minimal", typeof(IslandPage)),
        new("Theme: dark or light", typeof(IslandPage)),
        new("Accent colour", typeof(IslandPage)),
        new("Wallpaper colour", typeof(IslandPage)),
        new("Opacity", typeof(IslandPage)),
        new("Dock: top, left, right", typeof(IslandPage)),
        new("Displays and monitors", typeof(IslandPage)),
        new("Hide in fullscreen apps", typeof(IslandPage)),
        new("Reserve space", typeof(IslandPage)),
        new("Hover delay", typeof(IslandPage)),
        new("Modes", typeof(IslandPage)),
        new("Network use", typeof(NetworkPage)),
        new("Offline", typeof(NetworkPage)),
        new("Synced lyrics", typeof(NetworkPage)),
        new("Diagnostics", typeof(DiagnosticsPage)),
        new("Capabilities", typeof(DiagnosticsPage)),
        new("Recent errors", typeof(DiagnosticsPage)),
        new("Copy redacted report", typeof(DiagnosticsPage)),
        new("Safe mode", typeof(DiagnosticsPage)),
        new("Version", typeof(DiagnosticsPage)),
    ];
}
