namespace Islet.Core.Pet;

/// <summary>
/// PET-12 In love: petting is the pointer stroking back and forth over the pet. A stroke is a
/// change of horizontal direction after at least 12 DIPs of travel; two strokes within 1.5 s
/// count as a pet, and every stroke after that is another one.
/// </summary>
public sealed class PettingDetector
{
    public const double MinTravel = 12;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(1.5);

    private readonly List<TimeSpan> _strokes = [];
    private double _anchor = double.NaN;
    private double _extreme;
    private int _direction;

    /// <summary>Feeds a hover position; true when this move completed a pet.</summary>
    public bool Feed(TimeSpan at, double x)
    {
        if (double.IsNaN(_anchor))
        {
            _anchor = _extreme = x;
            return false;
        }

        var direction = Math.Sign(x - _extreme);
        if (direction == 0)
        {
            return false;
        }

        if (_direction == 0 || direction == _direction)
        {
            _direction = direction;
            _extreme = x;
            return false;
        }

        // Turned around: it was a stroke if it travelled far enough.
        var travelled = Math.Abs(_extreme - _anchor) >= MinTravel;
        _anchor = _extreme;
        _extreme = x;
        _direction = direction;
        if (!travelled)
        {
            return false;
        }

        _strokes.Add(at);
        _strokes.RemoveAll(s => at - s > Window);
        return _strokes.Count >= 2;
    }

    /// <summary>The pointer left the pet: strokes start over.</summary>
    public void Reset()
    {
        _anchor = double.NaN;
        _direction = 0;
        _strokes.Clear();
    }
}

/// <summary>
/// PET-16: typing rate from Raw Input event counts only (no key identities). A key press makes a
/// down and an up event. Typing means at least 2.5 presses a second over the last 10 s.
/// </summary>
public sealed class TypingRate
{
    public const double TypingPerSecond = 2.5;
    public static readonly TimeSpan Span = TimeSpan.FromSeconds(10);

    private readonly Queue<(TimeSpan At, long Events)> _samples = new();

    /// <summary>Feeds the running event count at time t; returns presses per second over the span.</summary>
    public double Feed(TimeSpan at, long events)
    {
        _samples.Enqueue((at, events));
        while (_samples.Count > 1 && at - _samples.Peek().At > Span)
        {
            _samples.Dequeue();
        }

        var (t0, e0) = _samples.Peek();
        var seconds = (at - t0).TotalSeconds;
        return seconds <= 0 ? 0 : (events - e0) / 2.0 / seconds;
    }

    public static bool IsTyping(double pressesPerSecond) => pressesPerSecond >= TypingPerSecond;
}
