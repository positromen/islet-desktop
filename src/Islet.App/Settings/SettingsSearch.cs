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
        new("Network use", typeof(NetworkPage)),
        new("Offline", typeof(NetworkPage)),
        new("Diagnostics", typeof(DiagnosticsPage)),
        new("Capabilities", typeof(DiagnosticsPage)),
        new("Recent errors", typeof(DiagnosticsPage)),
        new("Copy redacted report", typeof(DiagnosticsPage)),
        new("Safe mode", typeof(DiagnosticsPage)),
        new("Version", typeof(DiagnosticsPage)),
    ];
}
