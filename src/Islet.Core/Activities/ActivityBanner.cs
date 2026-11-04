namespace Islet.Core.Activities;

/// <summary>The banner rows the prototype draws in place of the plain peek line.</summary>
public enum BannerKind
{
    AgentDone,
    AgentFailed,
    Battery,
    Volume,
    NowPlaying,
}

/// <summary>
/// Pet v2 / colour refresh: what a banner row shows. <see cref="Name"/> is the bold part (the
/// project, the battery state, the track); <see cref="Detail"/> the grey part; <see cref="Trailing"/>
/// sits at the right end (a duration, "Open", a percentage). <see cref="Level"/> (0–1) drives the
/// battery's charge sweep and the volume bar.
/// </summary>
public sealed record ActivityBanner(BannerKind Kind, string Name, string? Detail = null, string? Trailing = null, double? Level = null, bool Charging = false)
{
    // The prototype's status colours.
    public const string Green = "#34C77B";
    public const string Red = "#FF4D4F";
    public const string Amber = "#FFB020";
    public const string Ink = "#F3F5F7";
    public const string Muted = "#8D95A3";

    /// <summary>The peek pill a banner needs (the prototype's sizes; a capsule is a little larger).</summary>
    public static (double Width, double Height) PeekSize(BannerKind kind, bool notch)
    {
        var (width, height) = kind switch
        {
            BannerKind.NowPlaying => (330.0, 46.0),
            BannerKind.AgentFailed => (310.0, 38.0),
            _ => (300.0, 38.0),
        };

        return notch ? (width, height) : (width + 20, height + 4);
    }

    /// <summary>The battery row's colour: green charging, red when low, ink otherwise.</summary>
    public static string BatteryColor(bool charging, int percent, int low = 20) =>
        charging ? Green : percent <= low ? Red : Ink;

    /// <summary>A whole-minute-and-second duration the way the prototype writes it ("4m 12s", "48s").</summary>
    public static string Duration(TimeSpan elapsed) => elapsed.TotalMinutes >= 1
        ? $"{(int)elapsed.TotalMinutes}m {elapsed.Seconds}s"
        : $"{Math.Max(0, (int)elapsed.TotalSeconds)}s";
}
