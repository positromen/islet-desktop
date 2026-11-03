namespace Islet.Core.Pet;

/// <summary>What the renderer draws this frame (DIPs at 100% scale; the renderer applies the scale).</summary>
public readonly record struct PipPose(
    ExpressionPreset Face,
    double Lid,
    double BreathX,
    double BreathY,
    double Bob,
    double LeftFootLift,
    double RightFootLift,
    int Facing,
    double LookX,
    double LookY,
    double SproutGlow,
    double Time);

/// <summary>
/// PET-11: procedural animation for the rig (SPEC §4.6). Breathing 3% at 0.25 Hz, a blink every
/// 3–7 s, a walk cycle at about 2.5 Hz, eased expression changes. Pure: the caller ticks it with
/// elapsed seconds and picks the frame rate from <see cref="Busy"/>.
/// </summary>
public sealed class PipAnimator
{
    public const double BreathHz = 0.25;
    public const double BreathAmount = 0.03;
    public const double WalkHz = 2.5;
    public const double BlinkSeconds = 0.16;
    public const double BlendSeconds = 0.25;
    public const double MinBlinkGap = 3;
    public const double MaxBlinkGap = 7;
    public const double FootLift = 3;
    public const double WalkBob = 1.5;

    private readonly Random _random;
    private ExpressionPreset _from = Expressions.For(PipExpression.Neutral);
    private ExpressionPreset _to = Expressions.For(PipExpression.Neutral);
    private double _blend = 1;
    private double _breathPhase;
    private double _walkPhase;
    private double _sproutPhase;
    private double _blinkIn;
    private double _blinkLeft;
    private double _time;
    private double _squash;
    private double _squashAge = SquashSeconds;

    public PipAnimator(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        _random = random;
        _blinkIn = NextGap();
        Tick(0);
    }

    public PipExpression Expression { get; private set; } = PipExpression.Neutral;

    public bool Walking { get; set; }

    /// <summary>1 faces right, −1 faces left.</summary>
    public int Facing { get; set; } = 1;

    /// <summary>Where the eyes look, −1 to 1 on each axis.</summary>
    public (double X, double Y) Look { get; set; }

    /// <summary>The sprout tip pulses in the accent while an agent works (SPEC §4.6).</summary>
    public bool SproutPulsing { get; set; }

    public const double SquashSeconds = 0.45;

    /// <summary>
    /// True while something needs full-rate frames (walk, blink, expression change, squash). The
    /// sprout pulse doesn't: it's a slow glow that the low-rate idle loop draws well enough, and an
    /// agent can work for hours.
    /// </summary>
    public bool Busy => Walking || _blinkLeft > 0 || _blend < 1 || _squashAge < SquashSeconds;

    /// <summary>Seconds until the next blink starts (the idle loop wakes for it).</summary>
    public double NextBlinkIn => _blinkLeft > 0 ? 0 : Math.Max(0, _blinkIn);

    public PipPose Pose { get; private set; }

    /// <summary>PET-07: squash on landing (0–0.5), springing back with one small overshoot.</summary>
    public void Squash(double amount)
    {
        _squash = Math.Clamp(amount, 0, 0.5);
        _squashAge = 0;
    }

    public void SetExpression(PipExpression expression)
    {
        if (expression == Expression)
        {
            return;
        }

        _from = CurrentFace();
        _to = Expressions.For(expression);
        _blend = 0;
        Expression = expression;
    }

    /// <summary>Advances time and returns <see cref="Busy"/>.</summary>
    public bool Tick(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.5);
        _time += seconds;
        _squashAge = Math.Min(SquashSeconds, _squashAge + seconds);
        _breathPhase = (_breathPhase + (seconds * BreathHz)) % 1;
        _blend = Math.Min(1, _blend + (seconds / BlendSeconds));
        _sproutPhase = SproutPulsing ? (_sproutPhase + (seconds * 0.8)) % 1 : 0;
        _walkPhase = Walking ? (_walkPhase + (seconds * WalkHz)) % 1 : 0;

        // Blinks only happen with open eyes.
        var face = CurrentFace();
        if (_blinkLeft > 0)
        {
            _blinkLeft = Math.Max(0, _blinkLeft - seconds);
        }
        else
        {
            _blinkIn -= seconds;
            if (_blinkIn <= 0)
            {
                _blinkIn = NextGap();
                if (face.Eyes is EyeStyle.Round or EyeStyle.Sparkle)
                {
                    _blinkLeft = BlinkSeconds;
                }
            }
        }

        var breath = Math.Sin(_breathPhase * 2 * Math.PI);
        var t = _squashAge / SquashSeconds;
        var squash = t >= 1 ? 0 : _squash * Math.Cos(t * Math.PI * 1.5) * (1 - t);
        var blink = _blinkLeft > 0 ? Math.Sin((1 - (_blinkLeft / BlinkSeconds)) * Math.PI) : 0;
        var step = Math.Sin(_walkPhase * 2 * Math.PI);
        Pose = new PipPose(
            face,
            Math.Max(face.Lid, blink),
            (1 - (breath * BreathAmount / 2)) * (1 + (squash * 0.6)),
            (1 + (breath * BreathAmount)) * (1 - squash),
            Walking ? -Math.Abs(step) * WalkBob : 0,
            Walking ? Math.Max(0, step) * FootLift : 0,
            Walking ? Math.Max(0, -step) * FootLift : 0,
            Facing >= 0 ? 1 : -1,
            Math.Clamp(Look.X, -1, 1),
            Math.Clamp(Look.Y, -1, 1),
            SproutPulsing ? 0.5 + (0.5 * Math.Sin(_sproutPhase * 2 * Math.PI)) : 0,
            _time);
        return Busy;
    }

    private ExpressionPreset CurrentFace() => Expressions.Blend(_from, _to, Ease(_blend));

    private static double Ease(double t) => t * t * (3 - (2 * t));

    private double NextGap() => MinBlinkGap + (_random.NextDouble() * (MaxBlinkGap - MinBlinkGap));
}
