namespace Islet.Core.Pet;

/// <summary>A pose to hold and a moment to say (BubbleLines) for something the island announced.</summary>
public readonly record struct PetReaction(string Clip, string? Moment, double Seconds);

/// <summary>
/// PET-27: how the pet reacts to the island's activities. Device and network events get their
/// own pose and line; battery has its own path (PetReactions); volume, brightness, music and agent
/// items are handled elsewhere or too frequent to comment on. Anything else gets a quick look up.
/// The ids are the ones the Controls services post with.
/// </summary>
public static class PetActivityReactions
{
    public const string HeadphonesId = "controls.headphones";
    public const string UsbId = "controls.usb";
    public const string NetworkId = "controls.network";
    public const string BatteryId = "controls.battery";

    private static readonly HashSet<string> Quiet = new(StringComparer.Ordinal) { BatteryId, "volume", "controls.mic", "controls.brightness" };

    public static PetReaction? For(string id, string source, string title)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(title);
        if (Quiet.Contains(id) || source is "agent" or "music" or "volume" or "brightness")
        {
            return null;
        }

        var on = title.Contains("connected", StringComparison.OrdinalIgnoreCase) && !title.Contains("disconnected", StringComparison.OrdinalIgnoreCase);
        return id switch
        {
            HeadphonesId => on ? new("kamen", "headphones-on", 2.5) : new("lookback", "headphones-off", 2.5),
            _ when id.StartsWith(UsbId, StringComparison.Ordinal) => on ? new("surprised", "usb-in", 2) : new("tongue", "usb-out", 2),
            _ when id.StartsWith("status.alert.", StringComparison.Ordinal) => new("panic", "hot", 3),
            NetworkId => title switch
            {
                "You're offline" => new("panic", "offline", 3),
                "Back online" => new("victory", "online", 2.5),
                _ => new("think", "no-internet", 2.5),
            },
            _ => new("surprised", null, 1.4),
        };
    }
}
