namespace Islet.Core.Pet;

/// <summary>Faces Pip can make: one per mood (PET-12) plus the looks reactions need (PET-14, PET-27).</summary>
public enum PipExpression
{
    Neutral,
    Happy,
    Curious,
    Focused,
    Sleepy,
    Asleep,
    Dizzy,
    Excited,
    InLove,
    Worried,
    Grin,
}

public enum EyeStyle
{
    Round,
    Closed,
    Spiral,
    Heart,
    Sparkle,
}

/// <summary>
/// One expression preset for the rig (SPEC §4.6). Lid 0 = open, 1 = closed. Smile −1 (frown) to
/// 1 (wide smile). MouthOpen 0–1. Brow values in DIPs at 100%. HeadTilt in degrees.
/// </summary>
public readonly record struct ExpressionPreset(
    EyeStyle Eyes,
    double Lid,
    double Pupil,
    double BrowRaise,
    double BrowTilt,
    double Smile,
    double MouthOpen,
    double Cheeks,
    double HeadTilt,
    bool Glasses,
    bool Sweat);

public static class Expressions
{
    public static ExpressionPreset For(PipExpression expression) => expression switch
    {
        PipExpression.Happy => new(EyeStyle.Round, 0.05, 1.0, 0.5, 0, 0.75, 0.1, 0.8, 0, false, false),
        PipExpression.Curious => new(EyeStyle.Round, 0, 1.15, 2.0, 1.5, 0.1, 0.25, 0.5, -10, false, false),
        PipExpression.Focused => new(EyeStyle.Round, 0.4, 0.9, -1.0, -1.0, 0, 0, 0.3, 0, true, false),
        PipExpression.Sleepy => new(EyeStyle.Round, 0.6, 0.9, -0.5, 0, 0.1, 0, 0.5, 4, false, false),
        PipExpression.Asleep => new(EyeStyle.Closed, 1, 1, -0.5, 0, 0.15, 0, 0.5, 6, false, false),
        PipExpression.Dizzy => new(EyeStyle.Spiral, 0, 1, 1.0, 2.0, -0.2, 0.35, 0.4, 0, false, false),
        PipExpression.Excited => new(EyeStyle.Sparkle, 0, 1.2, 1.5, 0, 1.0, 0.7, 0.9, 0, false, false),
        PipExpression.InLove => new(EyeStyle.Heart, 0, 1.1, 1.0, 0, 0.85, 0.2, 1.0, -4, false, false),
        PipExpression.Worried => new(EyeStyle.Round, 0.1, 0.95, 1.5, 2.5, -0.6, 0.15, 0.3, 0, false, true),
        PipExpression.Grin => new(EyeStyle.Closed, 1, 1, 0.8, 0, 1.0, 0.45, 1.0, 0, false, false),
        _ => new(EyeStyle.Round, 0, 1.0, 0, 0, 0.35, 0, 0.6, 0, false, false),
    };

    /// <summary>Moves from one preset toward another (t 0–1); styles and accessories switch half way.</summary>
    public static ExpressionPreset Blend(ExpressionPreset from, ExpressionPreset to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        var late = t >= 0.5 ? to : from;
        return new ExpressionPreset(
            late.Eyes,
            Lerp(from.Lid, to.Lid, t),
            Lerp(from.Pupil, to.Pupil, t),
            Lerp(from.BrowRaise, to.BrowRaise, t),
            Lerp(from.BrowTilt, to.BrowTilt, t),
            Lerp(from.Smile, to.Smile, t),
            Lerp(from.MouthOpen, to.MouthOpen, t),
            Lerp(from.Cheeks, to.Cheeks, t),
            Lerp(from.HeadTilt, to.HeadTilt, t),
            late.Glasses,
            late.Sweat);
    }

    private static double Lerp(double a, double b, double t) => a + ((b - a) * t);
}
