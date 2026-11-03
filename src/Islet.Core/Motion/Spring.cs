namespace Islet.Core.Motion;

/// <summary>
/// Spring feel as "response" (seconds for one undamped oscillation) and damping ratio
/// (1 = no overshoot, below 1 = bouncy). Same model as SPEC §4.5.
/// </summary>
public readonly record struct SpringParameters(double Response, double DampingRatio)
{
    /// <summary>Hover, peek, press feedback.</summary>
    public static SpringParameters Snappy { get; } = new(0.30, 0.86);

    /// <summary>Expand, collapse, resize, mode slide.</summary>
    public static SpringParameters Smooth { get; } = new(0.45, 1.0);

    /// <summary>Celebrations only.</summary>
    public static SpringParameters Bouncy { get; } = new(0.50, 0.70);
}

/// <summary>
/// One animated value driven by a damped harmonic oscillator. Each step uses the exact
/// closed-form solution, so it stays stable at any frame time. Retargeting keeps the velocity.
/// </summary>
public sealed class Spring(double value, SpringParameters parameters, double restThreshold = 0.01)
{
    private const double MaxStep = 0.1;

    public double Value { get; private set; } = value;

    public double Velocity { get; private set; }

    public double Target { get; private set; } = value;

    public SpringParameters Parameters { get; set; } = parameters;

    /// <summary>Distance (and speed per second) under which the spring counts as settled.</summary>
    public double RestThreshold { get; } = restThreshold;

    public bool IsAtRest => Value == Target && Velocity == 0;

    public void SetTarget(double target) => Target = target;

    /// <summary>Jumps straight to <paramref name="value"/> (reduced motion, first layout).</summary>
    public void Snap(double value)
    {
        Value = value;
        Target = value;
        Velocity = 0;
    }

    /// <summary>Advances by <paramref name="seconds"/>. Long gaps (a stalled frame) are capped so nothing teleports.</summary>
    public void Step(double seconds)
    {
        if (IsAtRest || seconds <= 0)
        {
            return;
        }

        var t = Math.Min(seconds, MaxStep);
        var omega = 2 * Math.PI / Math.Max(Parameters.Response, 1e-3);
        var zeta = Math.Max(Parameters.DampingRatio, 0);
        var x0 = Value - Target;
        var v0 = Velocity;
        double x, v;

        if (zeta < 1)
        {
            var wd = omega * Math.Sqrt(1 - (zeta * zeta));
            var decay = Math.Exp(-zeta * omega * t);
            var b = (v0 + (zeta * omega * x0)) / wd;
            var cos = Math.Cos(wd * t);
            var sin = Math.Sin(wd * t);
            x = decay * ((x0 * cos) + (b * sin));
            v = decay * ((-zeta * omega * ((x0 * cos) + (b * sin))) + (wd * ((b * cos) - (x0 * sin))));
        }
        else if (zeta == 1)
        {
            var decay = Math.Exp(-omega * t);
            var b = v0 + (omega * x0);
            x = decay * (x0 + (b * t));
            v = decay * (b - (omega * (x0 + (b * t))));
        }
        else
        {
            var root = Math.Sqrt((zeta * zeta) - 1);
            var r1 = -omega * (zeta - root);
            var r2 = -omega * (zeta + root);
            var c2 = (v0 - (r1 * x0)) / (r2 - r1);
            var c1 = x0 - c2;
            var e1 = Math.Exp(r1 * t);
            var e2 = Math.Exp(r2 * t);
            x = (c1 * e1) + (c2 * e2);
            v = (c1 * r1 * e1) + (c2 * r2 * e2);
        }

        if (Math.Abs(x) < RestThreshold && Math.Abs(v) < RestThreshold * 10)
        {
            Snap(Target);
            return;
        }

        Value = Target + x;
        Velocity = v;
    }
}

/// <summary>Several springs that move together (width, height, corner radius, offset, opacity).</summary>
public sealed class SpringSet
{
    private readonly List<Spring> _springs = [];

    public Spring Add(Spring spring)
    {
        _springs.Add(spring);
        return spring;
    }

    public bool IsAtRest => _springs.TrueForAll(s => s.IsAtRest);

    public SpringParameters Parameters
    {
        set
        {
            foreach (var spring in _springs)
            {
                spring.Parameters = value;
            }
        }
    }

    public void Step(double seconds)
    {
        foreach (var spring in _springs)
        {
            spring.Step(seconds);
        }
    }

    public void SnapAll()
    {
        foreach (var spring in _springs)
        {
            spring.Snap(spring.Target);
        }
    }
}
