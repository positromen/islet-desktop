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
        new("Battery saver", typeof(GeneralPage)),
        new("Check for updates", typeof(GeneralPage)),
        new("Version", typeof(GeneralPage)),
        new("Pet", typeof(PetPage)),
        new("Pet character: Shin-chan or Pip", typeof(PetPage)),
        new("Pet size", typeof(PetPage)),
        new("Pet opacity", typeof(PetPage)),
        new("Pet sleeps after", typeof(PetPage)),
        new("Pet typing reaction", typeof(PetPage)),
        new("Find My Pet", typeof(PetPage)),
        new("Controls", typeof(ControlsPage)),
        new("Volume keys: Islet instead of Windows", typeof(ControlsPage)),
        new("Volume step", typeof(ControlsPage)),
        new("Headphone and USB alerts", typeof(ControlsPage)),
        new("Status", typeof(StatusPage)),
        new("Readings beside the pill", typeof(StatusPage)),
        new("Status refresh rate", typeof(StatusPage)),
        new("High use alerts", typeof(StatusPage)),
        new("Calendar", typeof(CalendarPage)),
        new("Add a Google or Outlook calendar", typeof(CalendarPage)),
        new("Add a meeting link", typeof(CalendarPage)),
        new("Meeting countdown", typeof(CalendarPage)),
        new("Shortcuts", typeof(ShortcutsPage)),
        new("Change a keyboard shortcut", typeof(ShortcutsPage)),
        new("Backups", typeof(BackupsPage)),
        new("Export an error report", typeof(DiagnosticsPage)),
        new("Wipe all Islet data", typeof(DiagnosticsPage)),
        new("Restore a backup", typeof(BackupsPage)),
        new("Back up now", typeof(BackupsPage)),
        new("Clipboard history", typeof(ClipboardPage)),
        new("Incognito clipboard", typeof(ClipboardPage)),
        new("Notifications", typeof(NotificationsPage)),
        new("Quiet hours", typeof(NotificationsPage)),
        new("Notification sounds", typeof(NotificationsPage)),
        new("Muted words", typeof(NotificationsPage)),
        new("Idle message", typeof(NotificationsPage)),
        new("Script templates (isletctl notify)", typeof(NotificationsPage)),
        new("History", typeof(HistoryPage)),
        new("Search history", typeof(HistoryPage)),
        new("Agents", typeof(AgentsPage)),
        new("Connect Claude Code", typeof(AgentsPage)),
        new("Disconnect Claude Code", typeof(AgentsPage)),
        new("Decision timeout", typeof(AgentsPage)),
        new("Agent sounds", typeof(AgentsPage)),
        new("Agent history", typeof(AgentsPage)),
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
