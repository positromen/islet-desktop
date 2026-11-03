namespace Islet.Core.Pet;

/// <summary>
/// PET-13: beats from the visualizer's band levels (MUS-07). Bass energy compared with its own
/// recent average: a beat is a rise well above the average, at least 280 ms after the last one
/// (up to ~210 BPM). Silence and steady noise produce no beats.
/// </summary>
public sealed class BeatDetector
{
    public const double MinGapSeconds = 0.28;
    public const double Sensitivity = 1.4;
    public const double Floor = 0.05;
    private const int History = 60;

    private readonly Queue<double> _recent = new();
    private double _sum;
    private double _previous;
    private double _lastBeat = double.NegativeInfinity;

    /// <summary>Feeds one frame of band levels (0–1) at time t (seconds); true on a beat.</summary>
    public bool Feed(double t, IReadOnlyList<float> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (levels.Count == 0)
        {
            return false;
        }

        // The two lowest bands carry the kick.
        var energy = levels.Count > 1 ? (levels[0] + levels[1]) / 2.0 : levels[0];
        var average = _recent.Count > 0 ? _sum / _recent.Count : energy;
        var beat = energy > Floor
            && energy > average * Sensitivity
            && energy > _previous
            && t - _lastBeat >= MinGapSeconds
            && _recent.Count >= 10;

        _recent.Enqueue(energy);
        _sum += energy;
        if (_recent.Count > History)
        {
            _sum -= _recent.Dequeue();
        }

        _previous = energy;
        if (beat)
        {
            _lastBeat = t;
        }

        return beat;
    }
}

/// <summary>A battery reading: percent 0–100 and whether it's charging (no battery → null reading).</summary>
public readonly record struct BatteryReading(int Percent, bool Charging);

/// <summary>PET-14: what a battery change means for the pet.</summary>
public static class BatteryReactions
{
    public const int Low = 20;

    /// <summary>The moment to react to, if any: "battery-low", "charging" or "battery-full".</summary>
    public static string? For(BatteryReading? previous, BatteryReading current)
    {
        if (previous is not { } before)
        {
            return current.Percent < Low && !current.Charging ? "battery-low" : null;
        }

        if (current.Charging && !before.Charging)
        {
            return "charging";
        }

        if (current.Percent >= 100 && before.Percent < 100 && current.Charging)
        {
            return "battery-full";
        }

        return current.Percent < Low && before.Percent >= Low && !current.Charging ? "battery-low" : null;
    }

    public static bool IsLow(BatteryReading reading) => reading.Percent < Low && !reading.Charging;
}

/// <summary>
/// PET-15: CPU above 85% for 30 s makes the pet hot (sweat, then dizzy); it cools down after 10 s
/// below 70%. Samples come every few seconds.
/// </summary>
public sealed class HeatTracker
{
    public const double HotPercent = 85;
    public const double CoolPercent = 70;
    public static readonly TimeSpan HotAfter = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan CoolAfter = TimeSpan.FromSeconds(10);

    private TimeSpan? _aboveSince;
    private TimeSpan? _belowSince;

    public bool Hot { get; private set; }

    /// <summary>Feeds a CPU sample at time t; returns true when the hot state changed.</summary>
    public bool Feed(TimeSpan t, double percent)
    {
        var was = Hot;
        if (percent >= HotPercent)
        {
            _aboveSince ??= t;
            _belowSince = null;
            if (t - _aboveSince >= HotAfter)
            {
                Hot = true;
            }
        }
        else
        {
            _aboveSince = null;
            if (percent < CoolPercent)
            {
                _belowSince ??= t;
                if (t - _belowSince >= CoolAfter)
                {
                    Hot = false;
                }
            }
        }

        return Hot != was;
    }
}
