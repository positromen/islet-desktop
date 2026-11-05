using Islet.Core.Pet;

namespace Islet.Core.Power;

/// <summary>PLT-20: when Islet runs lighter.</summary>
public enum PowerSaverMode
{
    /// <summary>On battery below <see cref="PowerSaverPolicy.LowPercent"/>%, or while Windows Energy Saver is on.</summary>
    Auto,

    /// <summary>Always lighter, even on mains power.</summary>
    Always,

    /// <summary>Never: full animation whatever the battery.</summary>
    Off,
}

/// <summary>Whether the saver is on and, for the note and the log, why.</summary>
public readonly record struct PowerSaverState(bool Active, string Reason)
{
    public static PowerSaverState Inactive { get; } = new(false, string.Empty);
}

/// <summary>
/// PLT-20: what changes when the saver is on: a 30 fps cap on animation, no visualizer and no
/// ambient glow, a calmer pet and slower system sampling. Pure, so the rules are tested here.
/// </summary>
public static class PowerSaverPolicy
{
    public const int LowPercent = 20;

    public const double FrameCap = 30;

    /// <summary>System readings are taken this many times less often.</summary>
    public const int SamplingSlowdown = 2;

    /// <summary>The pet's idle animation runs at this fraction of its normal rate.</summary>
    public const double PetPace = 0.5;

    public static PowerSaverState Decide(PowerSaverMode mode, BatteryReading? battery, bool energySaverOn) => mode switch
    {
        PowerSaverMode.Off => PowerSaverState.Inactive,
        PowerSaverMode.Always => new(true, "always on in Settings"),
        _ when energySaverOn => new(true, "Windows Energy Saver is on"),
        _ when battery is { Charging: false, Percent: < LowPercent } b => new(true, $"battery at {b.Percent}%"),
        _ => PowerSaverState.Inactive,
    };
}
