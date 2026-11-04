using Islet.Core.Activities;
using Islet.Core.Pet;

namespace Islet.Core.Controls;

public enum BatteryAlertKind
{
    PluggedIn,
    Unplugged,
    Full,
    Low,
}

/// <summary>An island activity for a battery change (ACT-05/06).</summary>
public sealed record BatteryAlert(BatteryAlertKind Kind, string Title, string Glyph, string? Glow, ActivityPriority Priority);

/// <summary>
/// ACT-05/06: plugged in, unplugged and fully charged; low-battery alerts at the configured
/// levels (20, 10 and 5% by default), each once per discharge, the lowest at High priority.
/// Charging resets the low alerts.
/// </summary>
public sealed class BatteryAlerts
{
    public const string Green = "#34C77B";
    public const string Amber = "#FFB020";
    public const string Red = "#FF4D4F";

    private readonly HashSet<int> _fired = [];
    private BatteryReading? _last;

    public BatteryAlert? Next(BatteryReading now, IReadOnlyList<int> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        var before = _last;
        _last = now;
        if (now.Charging)
        {
            _fired.Clear();
        }

        if (before is not { } was)
        {
            // First reading: only a battery that is already low is worth saying.
            return now.Charging ? null : Low(now, levels);
        }

        if (now.Charging && !was.Charging)
        {
            return now.Percent >= 100
                ? new BatteryAlert(BatteryAlertKind.Full, "Fully charged", Glyph(100, charging: true), Green, ActivityPriority.Normal)
                : new BatteryAlert(BatteryAlertKind.PluggedIn, $"Charging · {now.Percent}%", Glyph(now.Percent, charging: true), Green, ActivityPriority.Normal);
        }

        if (!now.Charging && was.Charging)
        {
            return Low(now, levels) ?? new BatteryAlert(BatteryAlertKind.Unplugged, $"On battery · {now.Percent}%", Glyph(now.Percent, charging: false), null, ActivityPriority.Normal);
        }

        if (now.Charging && now.Percent >= 100 && was.Percent < 100)
        {
            return new BatteryAlert(BatteryAlertKind.Full, "Fully charged", Glyph(100, charging: true), Green, ActivityPriority.Normal);
        }

        return now.Charging ? null : Low(now, levels);
    }

    /// <summary>The highest configured level the battery is at or below and hasn't been announced this discharge.</summary>
    private BatteryAlert? Low(BatteryReading now, IReadOnlyList<int> levels)
    {
        var crossed = levels.Where(l => now.Percent <= l).ToList();
        if (crossed.Count == 0)
        {
            return null;
        }

        // Announce the lowest level reached; mark every crossed level as said, so dropping 25 → 9
        // gives one alert, not three.
        var lowest = crossed.Min();
        var fresh = false;
        foreach (var level in crossed)
        {
            fresh |= _fired.Add(level);
        }
        if (!fresh)
        {
            return null;
        }

        var critical = lowest == levels.Min();
        return new BatteryAlert(
            BatteryAlertKind.Low,
            critical ? $"Battery very low · {now.Percent}%" : $"Battery low · {now.Percent}%",
            Glyph(now.Percent, charging: false),
            critical ? Red : Amber,
            critical ? ActivityPriority.High : ActivityPriority.Normal);
    }

    /// <summary>The prototype's battery row for an alert: the state on the left, the percentage on the right.</summary>
    public static ActivityBanner BannerFor(BatteryAlert alert, BatteryReading now)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var name = alert.Kind switch
        {
            BatteryAlertKind.PluggedIn => "Charging",
            BatteryAlertKind.Full => "Fully charged",
            BatteryAlertKind.Unplugged => "On battery",
            _ => alert.Priority == ActivityPriority.High ? "Battery very low" : "Low battery",
        };

        return new ActivityBanner(BannerKind.Battery, name, alert.Kind == BatteryAlertKind.Low ? "Plug in soon" : null, $"{now.Percent}%", Math.Clamp(now.Percent, 0, 100) / 100.0, now.Charging);
    }

    /// <summary>Segoe Fluent battery glyphs: Battery0–9 are U+E850–E859, Battery10 U+E83F; charging U+E83E.</summary>
    public static string Glyph(int percent, bool charging) =>
        charging ? "" : percent >= 95 ? "" : ((char)(0xE850 + Math.Clamp(percent, 0, 100) / 10)).ToString();
}
