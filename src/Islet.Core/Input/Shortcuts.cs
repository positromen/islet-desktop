namespace Islet.Core.Input;

/// <summary>One global shortcut Islet offers: its id, what it does and the chord it ships with.</summary>
public sealed record ShortcutDefinition(string Id, string Label, KeyChord Default, bool DeveloperOnly = false);

/// <summary>
/// CUS-11: the global shortcuts, their defaults, and the owner's changes (chord text per id; an
/// empty string turns one off). A change is refused when the chord lacks Ctrl, Alt or Win, or when
/// another Islet shortcut already uses it; chords other apps hold are checked by the Platform.
/// </summary>
public static class Shortcuts
{
    public static IReadOnlyList<ShortcutDefinition> All { get; } =
    [
        new("shortcut.toggle-island", "Show or hide the island", KeyChord.ToggleIsland),
        new("shortcut.launcher", "Search apps and calculate (Tools box)", KeyChord.Launcher),
        new("shortcut.clipboard", "Clipboard history", KeyChord.ClipboardHistory),
        new("shortcut.snip", "Snip or screenshot", KeyChord.Snip),
        new("shortcut.ocr", "Read the text in a region", KeyChord.Ocr),
        new("shortcut.color", "Colour picker", KeyChord.ColorPicker),
        new("shortcut.draw", "Draw on screen", KeyChord.Draw),
        new("shortcut.keep-awake", "Keep the PC awake", KeyChord.KeepAwake),
        new("shortcut.find-pet", "Find the pet", KeyChord.FindPet),
        new("shortcut.hud", "Developer HUD", KeyChord.DeveloperHud, DeveloperOnly: true),
    ];

    /// <summary>The chord in effect for a shortcut, or null when the owner turned it off.</summary>
    public static KeyChord? Effective(ShortcutDefinition shortcut, IReadOnlyDictionary<string, string>? chosen)
    {
        ArgumentNullException.ThrowIfNull(shortcut);
        if (chosen is null || !chosen.TryGetValue(shortcut.Id, out var text))
        {
            return shortcut.Default;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return KeyChord.Parse(text);
        }
        catch (FormatException)
        {
            return shortcut.Default; // A hand-edited setting that doesn't parse falls back to the default.
        }
    }

    /// <summary>Why <paramref name="chord"/> can't be used for <paramref name="id"/>, or null when it can (as far as Islet knows).</summary>
    public static string? Problem(string id, KeyChord chord, IReadOnlyDictionary<string, string>? chosen)
    {
        ArgumentNullException.ThrowIfNull(chord);
        if (!chord.Modifiers.HasFlag(KeyModifiers.Control) && !chord.Modifiers.HasFlag(KeyModifiers.Alt) && !chord.Modifiers.HasFlag(KeyModifiers.Windows))
        {
            return "Use Ctrl, Alt or Win with the key, so typing never triggers it.";
        }

        var clash = All.FirstOrDefault(s => s.Id != id && Effective(s, chosen) == chord);
        return clash is null ? null : $"{chord} already opens \"{clash.Label}\".";
    }
}
