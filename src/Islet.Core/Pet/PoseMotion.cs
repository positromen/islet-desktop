namespace Islet.Core.Pet;

/// <summary>How a pose moves while it's held (the prototype's per-pose CSS animations).</summary>
public enum MotionKind
{
    None,
    Bob,
    Step,
    Jump,
    Shake,
    Sway,
    Wiggle,
    Breath,
}

/// <summary>A pose's motion: its kind and the length of one cycle in seconds.</summary>
public readonly record struct PoseMotion(MotionKind Kind, double Period)
{
    public static PoseMotion Still { get; } = new(MotionKind.None, 1);
}

/// <summary>
/// One moment of a motion, applied around the feet: a lift (up is positive) and a sideways shift as
/// fractions of the character's height, a tilt in degrees and a vertical stretch.
/// </summary>
public readonly record struct MotionFrame(double Lift, double Shift, double TiltDegrees, double StretchY)
{
    public static MotionFrame Rest { get; } = new(0, 0, 0, 1);
}

/// <summary>
/// The prototype's motions ("Islet Top and Pet": petBob, petStep, petJump, petShake, petSway,
/// petWiggle, petBreath), with the sizes converted from its 68 px pet to fractions of the
/// character's height, so they look the same at every pet size.
/// </summary>
public static class PoseMotions
{
    // 3 px, 24 px and 2 px of a 68 px pet.
    private const double BobLift = 3.0 / 68;
    private const double JumpLift = 24.0 / 68;
    private const double ShakeShift = 2.0 / 68;

    private static readonly Dictionary<string, PoseMotion> ByClip = new(StringComparer.Ordinal)
    {
        ["jumpUp"] = new(MotionKind.Jump, 0.8),
        ["joy"] = new(MotionKind.Jump, 0.7),
        ["victory"] = new(MotionKind.Bob, 0.5),
        ["scared"] = new(MotionKind.Shake, 0.22),
        ["tantrum"] = new(MotionKind.Shake, 0.35),
        ["sweat"] = new(MotionKind.Shake, 0.25),
        ["shiver"] = new(MotionKind.Shake, 0.12),
        ["dizzy"] = new(MotionKind.Sway, 1),
        ["dizzy2"] = new(MotionKind.Sway, 1),
        ["wave"] = new(MotionKind.Bob, 1),
        ["laptop"] = new(MotionKind.Bob, 1.6),
        ["charger"] = new(MotionKind.Bob, 1.2),
        ["love"] = new(MotionKind.Bob, 0.9),
        ["excited"] = new(MotionKind.Bob, 0.45),
        ["laugh"] = new(MotionKind.Bob, 0.4),
        ["wiggle"] = new(MotionKind.Wiggle, 0.36),
        ["walk"] = new(MotionKind.Step, 0.4),
        ["flowers"] = new(MotionKind.Step, 0.4),
        ["sleep"] = new(MotionKind.Breath, 2.4),
        ["asleep"] = new(MotionKind.Breath, 2.4),
        ["kamen"] = new(MotionKind.Bob, 0.6),
    };

    public static PoseMotion For(string clip) => ByClip.GetValueOrDefault(clip, PoseMotion.Still);

    /// <summary>The motion at <paramref name="time"/> seconds.</summary>
    public static MotionFrame At(PoseMotion motion, double time)
    {
        if (motion.Kind == MotionKind.None || motion.Period <= 0)
        {
            return MotionFrame.Rest;
        }

        var phase = ((time / motion.Period) % 1 + 1) % 1;

        // CSS ease-in-out between the keyframes, approximated by a sine.
        var wave = Math.Sin(phase * Math.PI);
        return motion.Kind switch
        {
            MotionKind.Bob or MotionKind.Step => new MotionFrame(BobLift * wave * wave, 0, 0, 1),
            MotionKind.Breath => new MotionFrame(0, 0, 0, 1 + (0.035 * wave * wave)),
            MotionKind.Sway => new MotionFrame(0, 0, -4 * Math.Cos(phase * 2 * Math.PI), 1),
            MotionKind.Wiggle => new MotionFrame(0, 0, -7 * Math.Sin(phase * 2 * Math.PI), 1),
            MotionKind.Shake => Shake(phase),
            MotionKind.Jump => Jump(phase),
            _ => MotionFrame.Rest,
        };
    }

    // petShake: 0 → (-2 px, -3°) at 25% → 0 at 50% → (+2 px, +3°) at 75% → 0.
    private static MotionFrame Shake(double phase)
    {
        var s = Math.Sin(phase * 2 * Math.PI);
        return new MotionFrame(0, -ShakeShift * s, -3 * s, 1);
    }

    // petJump: a squat (2 px down, 0.9 tall) at 12%, the top (24 px up, 1.04 tall) at 45%,
    // landing squashed (0.96) at 80%, standing again at 100%.
    private static MotionFrame Jump(double phase)
    {
        (double At, double Lift, double Stretch)[] keys = [(0, 0, 1), (0.12, -2.0 / 68, 0.9), (0.45, JumpLift, 1.04), (0.8, 0, 0.96), (1, 0, 1)];
        for (var i = 1; i < keys.Length; i++)
        {
            if (phase <= keys[i].At)
            {
                var (a, b) = (keys[i - 1], keys[i]);
                var t = (phase - a.At) / (b.At - a.At);
                t = t * t * (3 - (2 * t));
                return new MotionFrame(a.Lift + ((b.Lift - a.Lift) * t), 0, 0, a.Stretch + ((b.Stretch - a.Stretch) * t));
            }
        }

        return MotionFrame.Rest;
    }
}
