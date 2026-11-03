using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>Expanded content for a mode whose real view arrives later: an empty state that invites an action.</summary>
public sealed record ModePlaceholder(string Title, string Body);

/// <summary>M1 placeholder modes (DESIGN.md §4.3). Real content lands in M2, M5, M6 and M7.</summary>
public sealed class PlaceholderModule(string id, string title, string glyph, int order, double height, string peek, ModePlaceholder content) : IIslandModule
{
    public string Id => id;

    public string Title => title;

    public string Glyph => glyph;

    public int Order => order;

    public double ExpandedHeight => height;

    public string PeekSummary => peek;

    public object CreateExpandedView() => content;

    public void Activate()
    {
        // Placeholders have no producers to start.
    }

    public void Deactivate()
    {
        // Nothing to stop.
    }

    public static IReadOnlyList<IslandModuleRegistration> Registrations { get; } =
    [
        new("music", 1, () => new PlaceholderModule("music", "Music", "", 1, 180, "Nothing playing", new("Nothing playing", "Start music in any app to see it here."))),
        new("controls", 2, () => new PlaceholderModule("controls", "Command center", "", 2, 300, "Quick controls", new("Command center", "Volume, brightness and quick toggles arrive here."))),
        new("status", 3, () => new PlaceholderModule("status", "System status", "", 3, 220, "All quiet", new("System status", "CPU, memory and battery arrive here."))),
        new("calendar", 4, () => new PlaceholderModule("calendar", "Calendar", "", 4, 260, "No calendar yet", new("No calendar yet", "Add a calendar feed in settings to see today here."))),
    ];
}
