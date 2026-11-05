using System.Globalization;

namespace Islet.Core.Input;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>A global shortcut such as Ctrl+Alt+I. <see cref="Key"/> is a Windows virtual-key code.</summary>
public sealed record KeyChord(KeyModifiers Modifiers, int Key)
{
    public static KeyChord ToggleIsland { get; } = Parse("Ctrl+Alt+I");

    public static KeyChord DeveloperHud { get; } = Parse("Ctrl+Alt+Shift+D");

    /// <summary>PET-09: Find My Pet.</summary>
    public static KeyChord FindPet { get; } = Parse("Ctrl+Alt+P");

    /// <summary>TLS-02: clipboard history.</summary>
    public static KeyChord ClipboardHistory { get; } = Parse("Ctrl+Alt+V");

    /// <summary>TLS-08: snip or screenshot.</summary>
    public static KeyChord Snip { get; } = Parse("Ctrl+Alt+X");

    /// <summary>TLS-05: read the text in a region.</summary>
    public static KeyChord Ocr { get; } = Parse("Ctrl+Alt+O");

    /// <summary>TLS-10: the on-screen colour picker.</summary>
    public static KeyChord ColorPicker { get; } = Parse("Ctrl+Alt+C");

    /// <summary>TLS-12: draw on screen.</summary>
    public static KeyChord Draw { get; } = Parse("Ctrl+Alt+D");

    /// <summary>TLS-23: the launcher (the Tools box with the keyboard). Ctrl+Alt+Space is taken on the owner's PC.</summary>
    public static KeyChord Launcher { get; } = Parse("Ctrl+Alt+L");

    /// <summary>TLS-19: keep-awake on or off.</summary>
    public static KeyChord KeepAwake { get; } = Parse("Ctrl+Alt+K");

    /// <summary>Ctrl+Alt is AltGr on many non-US layouts, so these chords may clash with typing.</summary>
    public bool UsesAltGr => Modifiers.HasFlag(KeyModifiers.Control) && Modifiers.HasFlag(KeyModifiers.Alt);

    /// <summary>Parses "Ctrl+Alt+I", "Ctrl+Shift+F5", "Win+Space". Letters, digits, F1–F24, Space.</summary>
    public static KeyChord Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var modifiers = KeyModifiers.None;
        int? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (raw.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL":
                    modifiers |= KeyModifiers.Control;
                    break;
                case "ALT":
                    modifiers |= KeyModifiers.Alt;
                    break;
                case "SHIFT":
                    modifiers |= KeyModifiers.Shift;
                    break;
                case "WIN" or "WINDOWS":
                    modifiers |= KeyModifiers.Windows;
                    break;
                default:
                    key = key is null ? ParseKey(raw) : throw new FormatException($"\"{text}\" has more than one key.");
                    break;
            }
        }

        return new KeyChord(modifiers, key ?? throw new FormatException($"\"{text}\" has no key."));
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(KeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(KeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(KeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(KeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(KeyName(Key));
        return string.Join('+', parts);
    }

    private static int ParseKey(string raw)
    {
        var upper = raw.ToUpperInvariant();
        if (upper.Length == 1 && (char.IsAsciiLetterUpper(upper[0]) || char.IsAsciiDigit(upper[0])))
        {
            return upper[0];
        }

        if (upper == "SPACE")
        {
            return 0x20;
        }

        if (upper.Length is 2 or 3 && upper[0] == 'F'
            && int.TryParse(upper.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 24)
        {
            return 0x70 + n - 1;
        }

        throw new FormatException($"Unknown key \"{raw}\".");
    }

    private static string KeyName(int key) => key switch
    {
        0x20 => "Space",
        >= 0x70 and <= 0x87 => string.Create(CultureInfo.InvariantCulture, $"F{key - 0x70 + 1}"),
        _ => ((char)key).ToString(),
    };
}
