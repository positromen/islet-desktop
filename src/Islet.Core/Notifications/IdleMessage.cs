using System.Globalization;

namespace Islet.Core.Notifications;

/// <summary>What the collapsed island says when nothing else is going on.</summary>
public enum IdleMessageMode
{
    Off,
    Greeting,
    Date,
    Custom,
}

/// <summary>ISL-16 / CUS-10: the idle message setting. Off by default.</summary>
public sealed record IdleMessageSettings
{
    public const int MaxLength = 40;

    public IdleMessageMode Mode { get; set; } = IdleMessageMode.Off;

    /// <summary>The name in "Good morning, Siddhesh"; empty = no name.</summary>
    public string GreetingName { get; set; } = string.Empty;

    /// <summary>The owner's own line for <see cref="IdleMessageMode.Custom"/>.</summary>
    public string CustomText { get; set; } = string.Empty;
}

/// <summary>
/// ISL-16 / CUS-10: the idle line. Greetings follow the time of day (morning from 5, afternoon from
/// 12, evening from 17, and "Working late" from 22). The date reads "Wed 4 Nov". A custom line is
/// one line of at most 40 characters.
/// </summary>
public static class IdleMessage
{
    // Where the greeting changes; 29 is 5 tomorrow, so there is always a next one.
    private static readonly int[] GreetingHours = [5, 12, 17, 22, 29];

    public static string? For(IdleMessageSettings settings, DateTime local, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(culture);
        return settings.Mode switch
        {
            IdleMessageMode.Greeting => Greeting(local.Hour) + (NotifyCommand.Clip(settings.GreetingName, 24) is { } name ? $", {name}" : string.Empty),
            IdleMessageMode.Date => local.ToString("ddd d MMM", culture),
            IdleMessageMode.Custom => NotifyCommand.Clip(settings.CustomText, IdleMessageSettings.MaxLength),
            _ => null,
        };
    }

    /// <summary>The next local time the line can change: the next greeting boundary, or midnight for the date.</summary>
    public static DateTime? NextChange(IdleMessageSettings settings, DateTime local)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Mode switch
        {
            IdleMessageMode.Greeting => GreetingHours.Select(h => local.Date.AddHours(h)).First(t => t > local),
            IdleMessageMode.Date => local.Date.AddDays(1),
            _ => null,
        };
    }

    private static string Greeting(int hour) => hour switch
    {
        >= 5 and < 12 => "Good morning",
        >= 12 and < 17 => "Good afternoon",
        >= 17 and < 22 => "Good evening",
        _ => "Working late",
    };
}
