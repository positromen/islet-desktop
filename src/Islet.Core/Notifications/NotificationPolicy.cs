using System.Globalization;
using Islet.Core.Activities;

namespace Islet.Core.Notifications;

/// <summary>
/// ACT-12/15/16: the owner's rule for one source.
/// - <see cref="Priority"/> null keeps what the source sends; "critical" is the owner's choice to
///   let it through Do not disturb.
/// - <see cref="Sound"/> null keeps the source's own sound. It can also be "none", a bundled sound
///   name, or a path to the owner's .wav file.
/// </summary>
public sealed record SourceRule
{
    public string Source { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public string? Priority { get; set; }

    public string? Sound { get; set; }

    /// <summary>0–100.</summary>
    public int Volume { get; set; } = 80;
}

/// <summary>ACT-12: a daily quiet window ("22:00" to "07:00" crosses midnight). Start = End means off.</summary>
public sealed record QuietHours
{
    public bool Enabled { get; set; }

    public string Start { get; set; } = "22:00";

    public string End { get; set; } = "07:00";
}

/// <summary>What the policy made of a request: the banner to post (null = dropped), and the sound to play.</summary>
public sealed record PolicyDecision(ActivityRequest? Request, string? Sound, int Volume, string? DroppedBecause = null)
{
    public static PolicyDecision Drop(string reason) => new(null, null, 0, reason);
}

/// <summary>
/// ACT-12/14/15/16: one pure policy that every producer's banner passes through.
/// - Per source: on/off, priority mapping, sound and volume.
/// - Keyword mute.
/// - Quiet hours: they act like Do not disturb, so only Critical shows and makes a sound.
/// Ambient items (timers, the meeting countdown, live readings) and the volume and brightness OSDs
/// pass untouched: their own settings control them, and an OSD is feedback for the owner's key press.
/// </summary>
public static class NotificationPolicy
{
    public const string DefaultSound = "chime";

    public static IReadOnlyList<string> BundledSounds { get; } = ["chime", "done", "attention", "error", "timer", "soft"];

    /// <summary>The sources the Notifications page lists, with the names people know them by.</summary>
    public static IReadOnlyList<(string Source, string Name)> KnownSources { get; } =
    [
        ("agent", "AI agents"),
        ("notify", "Scripts (isletctl notify)"),
        ("calendar", "Calendar"),
        ("timer", "Timers"),
        ("music", "Now playing"),
        ("battery", "Battery"),
        ("controls", "Headphones"),
        ("usb", "USB drives"),
        ("network", "Network"),
        ("status", "High use alerts"),
    ];

    private static readonly HashSet<string> Exempt = new(StringComparer.Ordinal) { "volume", "brightness" };

    public static PolicyDecision Apply(ActivityRequest request, NotificationSettings settings, bool quiet)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(settings);
        if (request.Priority == ActivityPriority.Ambient || Exempt.Contains(request.Source))
        {
            return new PolicyDecision(request, null, 0);
        }

        var rule = settings.Rule(request.Source);
        var critical = request.Priority == ActivityPriority.Critical;
        if (!rule.Enabled && !critical)
        {
            return PolicyDecision.Drop("source off");
        }

        if (!critical && MutedBy(request, settings.MutedKeywords) is not null)
        {
            return PolicyDecision.Drop("muted keyword");
        }

        var priority = rule.Priority switch
        {
            "low" => ActivityPriority.Low,
            "normal" => ActivityPriority.Normal,
            "high" => ActivityPriority.High,
            "critical" => ActivityPriority.Critical,
            _ => request.Priority,
        };
        var mapped = priority == request.Priority ? request : request with { Priority = priority };
        return new PolicyDecision(mapped, SoundFor(request.Sound, rule, priority, quiet), Math.Clamp(rule.Volume, 0, 100));
    }

    /// <summary>A sound on its own (an agent waiting for input), under the same rules as a banner's.</summary>
    public static (string? Sound, int Volume) Sound(string source, string sound, ActivityPriority priority, NotificationSettings settings, bool quiet)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var rule = settings.Rule(source);
        return !rule.Enabled && priority != ActivityPriority.Critical
            ? (null, 0)
            : (SoundFor(sound, rule, priority, quiet), Math.Clamp(rule.Volume, 0, 100));
    }

    /// <summary>The first muted keyword found in the title or subtitle (case-insensitive), or null.</summary>
    public static string? MutedBy(ActivityRequest request, IReadOnlyList<string>? keywords)
    {
        ArgumentNullException.ThrowIfNull(request);
        foreach (var keyword in keywords ?? [])
        {
            var word = keyword?.Trim();
            if (word is { Length: >= 2 }
                && (request.Title.Contains(word, StringComparison.CurrentCultureIgnoreCase)
                    || (request.Subtitle?.Contains(word, StringComparison.CurrentCultureIgnoreCase) ?? false)))
            {
                return word;
            }
        }

        return null;
    }

    public static bool InQuietHours(QuietHours? hours, TimeOnly now)
    {
        if (hours is not { Enabled: true } || !TryWindow(hours, out var start, out var end) || start == end)
        {
            return false;
        }

        return start < end ? now >= start && now < end : now >= start || now < end;
    }

    /// <summary>When quiet hours next start or end (local time), or null when they're off.</summary>
    public static DateTimeOffset? NextQuietChange(QuietHours? hours, DateTimeOffset localNow)
    {
        if (hours is not { Enabled: true } || !TryWindow(hours, out var start, out var end) || start == end)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(localNow.DateTime);
        DateTimeOffset At(DateOnly day, TimeOnly time) => new(day.ToDateTime(time), localNow.Offset);
        return new[] { At(today, start), At(today, end), At(today.AddDays(1), start), At(today.AddDays(1), end) }
            .Where(t => t > localNow)
            .Min();
    }

    public static bool TryParseTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text?.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    private static bool TryWindow(QuietHours hours, out TimeOnly start, out TimeOnly end)
    {
        end = default;
        return TryParseTime(hours.Start, out start) & TryParseTime(hours.End, out end);
    }

    private static string? SoundFor(string? requested, SourceRule rule, ActivityPriority priority, bool quiet)
    {
        if (quiet && priority != ActivityPriority.Critical)
        {
            return null;
        }

        var sound = rule.Sound ?? requested;
        return sound switch
        {
            null or "none" => null,
            "default" => DefaultSound,
            _ => sound,
        };
    }
}
