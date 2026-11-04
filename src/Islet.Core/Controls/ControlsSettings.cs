namespace Islet.Core.Controls;

/// <summary>M5 Command center settings.</summary>
public sealed record ControlsSettings
{
    /// <summary>CTL-16: volume change per wheel notch, in percent.</summary>
    public int WheelStepPercent { get; set; } = 2;

    /// <summary>CTL-14: swallow the volume keys and show Islet's OSD instead of Windows'. Off until switched on.</summary>
    public bool ReplaceVolumeFlyout { get; set; }

    /// <summary>CTL-18 / ACT-08: an activity and a glow flash when headphones connect.</summary>
    public bool HeadphoneAlerts { get; set; } = true;

    /// <summary>CTL-19 / ACT-07: an activity when a USB device is plugged in or removed.</summary>
    public bool UsbAlerts { get; set; } = true;

    /// <summary>ACT-06: low-battery alert levels, highest first.</summary>
    public IReadOnlyList<int> LowBatteryLevels { get; set; } = [20, 10, 5];

    public ControlsSettings Normalized() => this with
    {
        WheelStepPercent = Math.Clamp(WheelStepPercent, 1, 10),
        LowBatteryLevels = [.. (LowBatteryLevels ?? [20, 10, 5]).Where(l => l is > 0 and < 100).Distinct().OrderDescending().Take(4)],
    };

    // Records compare lists by reference; settings change detection needs the values.
    public bool Equals(ControlsSettings? other) =>
        other is not null
        && WheelStepPercent == other.WheelStepPercent
        && ReplaceVolumeFlyout == other.ReplaceVolumeFlyout
        && HeadphoneAlerts == other.HeadphoneAlerts
        && UsbAlerts == other.UsbAlerts
        && (LowBatteryLevels ?? []).SequenceEqual(other.LowBatteryLevels ?? []);

    public override int GetHashCode() => HashCode.Combine(WheelStepPercent, ReplaceVolumeFlyout, HeadphoneAlerts, UsbAlerts, (LowBatteryLevels ?? []).Count);
}

/// <summary>The default speakers and microphone as the island shows them.</summary>
public sealed record EndpointState(string? OutputName, float? Volume, bool Muted, string? InputName, bool? MicMuted, AudioFormFactor OutputForm);

/// <summary>Endpoint form factors from PKEY_AudioEndpoint_FormFactor (the EndpointFormFactor enum).</summary>
public enum AudioFormFactor
{
    RemoteNetwork = 0,
    Speakers = 1,
    LineLevel = 2,
    Headphones = 3,
    Microphone = 4,
    Headset = 5,
    Handset = 6,
    UnknownDigitalPassthrough = 7,
    Spdif = 8,
    DigitalAudioDisplay = 9,
    Unknown = 10,
}

public static class AudioDevices
{
    /// <summary>CTL-18: headphones and headsets get the connection alert; speakers and displays don't.</summary>
    public static bool IsHeadphones(AudioFormFactor form) => form is AudioFormFactor.Headphones or AudioFormFactor.Headset or AudioFormFactor.Handset;

    /// <summary>A Bluetooth endpoint's id names its transport; Bluetooth headphones often report Unknown or Speakers.</summary>
    public static bool LooksLikeHeadphones(AudioFormFactor form, string? name) =>
        IsHeadphones(form)
        || (name is not null && (name.Contains("headphone", StringComparison.OrdinalIgnoreCase)
            || name.Contains("headset", StringComparison.OrdinalIgnoreCase)
            || name.Contains("earbud", StringComparison.OrdinalIgnoreCase)
            || name.Contains("buds", StringComparison.OrdinalIgnoreCase)
            || name.Contains("airpods", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Wheel notches (120 per notch) to a volume change on the 0–1 scale.</summary>
    public static float WheelStep(int delta, int stepPercent) => stepPercent / 100f * delta / 120f;
}

/// <summary>What the island shows for a volume, mute or microphone change (ACT-03).</summary>
public sealed record VolumeOsdItem(string Id, string Title, string Glyph);

/// <summary>
/// ACT-03: turns a change in the speakers or microphone into the island's OSD, whoever made it
/// (volume keys, the Windows flyout, another app). A switch of output device shows nothing here;
/// the headphone alert covers that.
/// </summary>
public static class VolumeOsd
{
    public const string VolumeId = "volume";
    public const string MicId = "controls.mic";

    public static VolumeOsdItem? For(EndpointState? before, EndpointState now)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (before is null || before.OutputName != now.OutputName)
        {
            return null;
        }

        if (before.MicMuted is { } wasMic && now.MicMuted is { } isMic && wasMic != isMic)
        {
            return new VolumeOsdItem(MicId, isMic ? "Microphone off" : "Microphone on", isMic ? "" : "");
        }

        if (now.Volume is not { } level)
        {
            return null;
        }

        var percent = (int)Math.Round(level * 100);
        if (before.Muted != now.Muted)
        {
            return now.Muted ? new VolumeOsdItem(VolumeId, "Muted", "") : new VolumeOsdItem(VolumeId, $"Volume {percent}%", Glyph(percent));
        }

        return before.Volume is { } was && Math.Abs(was - level) >= 0.005f
            ? new VolumeOsdItem(VolumeId, now.Muted ? $"Volume {percent}% (muted)" : $"Volume {percent}%", now.Muted ? "" : Glyph(percent))
            : null;
    }

    /// <summary>The prototype's volume row (glyph, bar, number); the microphone keeps its plain line.</summary>
    public static Activities.ActivityBanner? BannerFor(VolumeOsdItem item, EndpointState now)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(now);
        if (item.Id != VolumeId || now.Volume is not { } level)
        {
            return null;
        }

        var percent = (int)Math.Round(level * 100);
        return new Activities.ActivityBanner(Activities.BannerKind.Volume, now.Muted ? "Muted" : "Volume", Trailing: now.Muted ? "0" : $"{percent}", Level: now.Muted ? 0 : level);
    }

    public static string Glyph(int percent) => percent == 0 ? "" : percent < 34 ? "" : percent < 67 ? "" : "";
}
