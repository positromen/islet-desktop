using System.Text.Json.Serialization;

namespace Islet.Core.Notifications;

// Shared with isletctl (NativeAOT) by source link: BCL only, no reflection, source-generated JSON.

/// <summary>
/// ACT-11: a banner a script asks for with <c>isletctl notify</c>. Every field is plain text:
/// nothing in it is run, opened or interpreted, and <see cref="Icon"/> is a name from a short list.
/// </summary>
public sealed record NotifyMessage(string? Title, string? Body = null, string? Icon = null, string? Priority = null, string? Sound = null, string? Template = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NotifyMessage))]
public sealed partial class NotifyJsonContext : JsonSerializerContext;

/// <summary>The <c>notify</c> command line, its limits and its vocabulary.</summary>
public static class NotifyCommand
{
    public const string Kind = "notify";
    public const int TitleMax = 80;
    public const int BodyMax = 200;

    public static IReadOnlyList<string> Priorities { get; } = ["low", "normal", "high"];

    public static IReadOnlyList<string> Icons { get; } = ["bell", "info", "check", "warning", "error", "build", "rocket", "mail", "chat", "clock", "heart", "star"];

    public const string Usage = """
        Usage: isletctl notify --title <text> [--body <text>] [--icon <name>] [--priority low|normal|high] [--sound <name>|none] [--template <name>]

        Shows a banner in the island. Text is shown as written (title up to 80, body up to 200 characters).
        Icons: bell, info, check, warning, error, build, rocket, mail, chat, clock, heart, star.
        A saved template (Settings > Notifications) fills in anything you leave out.
        Exits quietly when Islet isn't running.
        """;

    /// <summary>The message, or why the arguments are wrong (for the usage line).</summary>
    public static (NotifyMessage? Message, string? Error) Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? title = null, body = null, icon = null, priority = null, sound = null, template = null;
        for (var i = 0; i < args.Count; i++)
        {
            var flag = args[i];
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return (null, $"{flag} needs a value.");
            }

            var value = args[++i];
            switch (flag)
            {
                case "--title" or "-t":
                    title = value;
                    break;
                case "--body" or "-b":
                    body = value;
                    break;
                case "--icon" or "-i":
                    icon = value.ToLowerInvariant();
                    if (!Icons.Contains(icon))
                    {
                        return (null, $"Unknown icon \"{value}\". Use one of: {string.Join(", ", Icons)}.");
                    }

                    break;
                case "--priority" or "-p":
                    priority = value.ToLowerInvariant();
                    if (!Priorities.Contains(priority))
                    {
                        return (null, $"Priority must be low, normal or high (not \"{value}\").");
                    }

                    break;
                case "--sound" or "-s":
                    sound = value.ToLowerInvariant();
                    break;
                case "--template":
                    template = value;
                    break;
                default:
                    return (null, $"Unknown option \"{flag}\".");
            }
        }

        if (string.IsNullOrWhiteSpace(title) && template is null)
        {
            return (null, "--title is required (or a --template that has one).");
        }

        return (new NotifyMessage(title, body, icon, priority, sound, template), null);
    }

    /// <summary>One line, control characters removed, cut to <paramref name="max"/> with an ellipsis.</summary>
    public static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var clean = new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        while (clean.Contains("  ", StringComparison.Ordinal))
        {
            clean = clean.Replace("  ", " ", StringComparison.Ordinal);
        }

        return clean.Length <= max ? clean : clean[..(max - 1)].TrimEnd() + "…";
    }
}
