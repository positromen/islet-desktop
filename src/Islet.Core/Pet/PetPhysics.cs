namespace Islet.Core.Pet;

/// <summary>What the pet is doing with its body (picks the sprite clip; the rig ignores most).</summary>
public enum PetActivity
{
    Standing,
    Walking,
    Talking,
    Held,
    Falling,
    Landing,
    Sitting,
    Napping,
    Dancing,
}

/// <summary>
/// PET-07: a thrown pet. Release velocity from the last ~80 ms of the drag, gravity, a bounce
/// off the side walls, and a landing on the floor with a squash that grows with the impact.
/// Coordinates are DIPs with y growing downward; the position is the ground point (feet).
/// </summary>
public sealed class PetPhysics
{
    public const double Gravity = 2600;
    public const double MaxSpeed = 3000;
    public const double WallBounce = 0.45;
    public const double FloorBounce = 0.22;

    /// <summary>Below this landing speed Pip stops instead of hopping again.</summary>
    public const double SettleSpeed = 380;

    public double X { get; private set; }

    public double Y { get; private set; }

    public double Vx { get; private set; }

    public double Vy { get; private set; }

    public bool Flying { get; private set; }

    /// <summary>Starts a throw from (x, y) with the release velocity (DIP/s), capped to <see cref="MaxSpeed"/>.</summary>
    public void Throw(double x, double y, double vx, double vy)
    {
        var speed = Math.Sqrt((vx * vx) + (vy * vy));
        var cap = speed > MaxSpeed ? MaxSpeed / speed : 1;
        (X, Y, Vx, Vy) = (x, y, vx * cap, vy * cap);
        Flying = true;
    }

    /// <summary>Caught mid-air (or never thrown): no flight.</summary>
    public void Stop()
    {
        (Vx, Vy) = (0, 0);
        Flying = false;
    }

    /// <summary>
    /// Advances the flight within the walls [left, right] above floorY. Returns the impact speed
    /// when Pip lands for good this step (squash grows with it), otherwise null.
    /// </summary>
    public double? Step(double seconds, double left, double right, double floorY)
    {
        if (!Flying)
        {
            return null;
        }

        // Fixed sub-steps keep fast throws stable at any frame rate.
        var remaining = Math.Clamp(seconds, 0, 0.1);
        while (remaining > 1e-6)
        {
            var dt = Math.Min(remaining, 1.0 / 240);
            remaining -= dt;
            Vy += Gravity * dt;
            X += Vx * dt;
            Y += Vy * dt;

            if (X < left || X > right)
            {
                X = Math.Clamp(X, left, right);
                Vx = -Vx * WallBounce;
            }

            if (Y >= floorY && Vy > 0)
            {
                Y = floorY;
                var impact = Vy;
                if (impact > SettleSpeed * 2)
                {
                    Vy = -impact * FloorBounce;
                    Vx *= 0.6;
                    continue;
                }

                Vx = 0;
                Vy = 0;
                Flying = false;
                return impact;
            }
        }

        return null;
    }

    /// <summary>Squash on landing, 0.12–0.45, from the impact speed.</summary>
    public static double SquashFor(double impact) => Math.Clamp(impact / 2400, 0.12, 0.45);
}

/// <summary>
/// PET-07: release velocity and "shaken while dragged" (→ Dizzy) from the drag's pointer samples.
/// A shake is several fast left-right reversals within a second; a slow drag never counts.
/// </summary>
public sealed class DragTracker
{
    public const int ShakeReversals = 4;
    public const double ShakeSpeed = 700;
    public static readonly TimeSpan ShakeWindow = TimeSpan.FromSeconds(1.2);
    public static readonly TimeSpan VelocityWindow = TimeSpan.FromMilliseconds(80);

    private readonly List<(TimeSpan At, double X, double Y)> _samples = [];
    private readonly List<TimeSpan> _reversals = [];
    private int _lastDirection;

    public bool Shaken { get; private set; }

    public void Begin(TimeSpan at, double x, double y)
    {
        _samples.Clear();
        _reversals.Clear();
        _lastDirection = 0;
        Shaken = false;
        _samples.Add((at, x, y));
    }

    public void Move(TimeSpan at, double x, double y)
    {
        if (_samples.Count > 0)
        {
            var (t0, x0, _) = _samples[^1];
            var dt = (at - t0).TotalSeconds;
            if (dt > 0)
            {
                var vx = (x - x0) / dt;
                if (Math.Abs(vx) >= ShakeSpeed)
                {
                    var direction = Math.Sign(vx);
                    if (_lastDirection != 0 && direction != _lastDirection)
                    {
                        _reversals.Add(at);
                    }

                    _lastDirection = direction;
                }
            }
        }

        _samples.Add((at, x, y));
        _samples.RemoveAll(s => at - s.At > ShakeWindow);
        _reversals.RemoveAll(r => at - r > ShakeWindow);
        if (_reversals.Count >= ShakeReversals)
        {
            Shaken = true;
        }
    }

    /// <summary>The pointer velocity over the last ~80 ms (DIP/s); zero if it stopped before release.</summary>
    public (double Vx, double Vy) ReleaseVelocity(TimeSpan at)
    {
        var recent = _samples.Where(s => at - s.At <= VelocityWindow).ToList();
        if (recent.Count < 2)
        {
            return (0, 0);
        }

        var (t0, x0, y0) = recent[0];
        var (t1, x1, y1) = recent[^1];
        var dt = (t1 - t0).TotalSeconds;
        return dt <= 0 ? (0, 0) : ((x1 - x0) / dt, (y1 - y0) / dt);
    }
}
