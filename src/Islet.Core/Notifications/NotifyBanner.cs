using Islet.Core.Activities;

namespace Islet.Core.Notifications;

/// <summary>ACT-11: a saved template; the message's own fields win over it.</summary>
public sealed record NotifyTemplate
{
    public string Name { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string? Icon { get; set; }

    public string? Priority { get; set; }

    public string? Sound { get; set; }
}

/// <summary>
/// ACT-11: turns a <see cref="NotifyMessage"/> (plus its template) into an island activity.
/// Scripts get Low, Normal or High; Critical (which breaks through Do not disturb) is never
/// granted from a script's own say-so.
/// </summary>
public static class NotifyBanner
{
    public const string Source = "notify";

    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.Ordinal)
    {
        ["bell"] = "",
        ["info"] = "",
        ["check"] = "",
        ["warning"] = "",
        ["error"] = "",
        ["build"] = "",
        ["rocket"] = "",
        ["mail"] = "",
        ["chat"] = "",
        ["clock"] = "",
        ["heart"] = "",
        ["star"] = "",
    };

    /// <summary>The activity for a message, or null when it ends up with no title.</summary>
    public static ActivityRequest? For(NotifyMessage message, NotifyTemplate? template, long sequence)
    {
        ArgumentNullException.ThrowIfNull(message);
        var title = NotifyCommand.Clip(message.Title ?? template?.Title, NotifyCommand.TitleMax);
        if (title is null)
        {
            return null;
        }

        var icon = message.Icon ?? template?.Icon ?? "bell";
        var priority = (message.Priority ?? template?.Priority ?? "normal") switch
        {
            "low" => ActivityPriority.Low,
            "high" => ActivityPriority.High,
            _ => ActivityPriority.Normal,
        };
        var sound = message.Sound ?? template?.Sound;
        if (sound is not null and not "none" && !NotificationPolicy.BundledSounds.Contains(sound))
        {
            sound = "default";
        }

        return new ActivityRequest(
            $"{Source}.{sequence}",
            Source,
            priority,
            title,
            NotifyCommand.Clip(message.Body, NotifyCommand.BodyMax),
            Glyphs.GetValueOrDefault(icon, Glyphs["bell"]),
            icon switch { "error" => "#FF5A5F", "warning" => "#FFB020", "check" => "#3DDC84", _ => null },
            priority switch { ActivityPriority.High => TimeSpan.FromSeconds(10), ActivityPriority.Low => TimeSpan.FromSeconds(4), _ => TimeSpan.FromSeconds(6) },
            Sound: sound is "none" ? null : sound ?? (priority == ActivityPriority.Low ? null : "default"));
    }
}
