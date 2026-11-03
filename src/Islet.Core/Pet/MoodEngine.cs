namespace Islet.Core.Pet;

/// <summary>PET-12: the seven moods (SPEC mood table).</summary>
public enum PetMood
{
    Happy,
    Curious,
    Focused,
    Sleepy,
    Dizzy,
    Excited,
    InLove,
}

/// <summary>Things that happen to the pet. One-off signals are pushed; ongoing ones are held on or off.</summary>
public enum PetSignal
{
    // One-off
    Petted,
    TaskCompleted,
    CursorNear,
    NewSong,
    NewDevice,
    MusicStarted,
    AgentSuccess,
    Achievement,
    Shaken,

    // Ongoing (held)
    Typing,
    AgentWorking,
    UserIdle,
    LowBattery,
    LateNight,
    HighCpu,
}

/// <summary>
/// PET-12: signals raise mood scores (0–1) that decay with a half-life per mood; Happy is the
/// resting baseline. The shown mood changes only when another mood beats it by a margin and the
/// current one has been shown for a minimum time, so moods never flicker at a threshold.
/// </summary>
public sealed class MoodEngine
{
    public const double Baseline = 0.3;
    public const double Margin = 0.12;
    public const double Threshold = 0.4;
    public static readonly TimeSpan MinDwell = TimeSpan.FromSeconds(4);

    private static readonly Dictionary<PetMood, double> HalfLife = new()
    {
        [PetMood.Curious] = 8,
        [PetMood.Focused] = 25,
        [PetMood.Sleepy] = 40,
        [PetMood.Dizzy] = 5,
        [PetMood.Excited] = 6,
        [PetMood.InLove] = 10,
        [PetMood.Happy] = 15,
    };

    private readonly TimeProvider _time;
    private readonly Dictionary<PetMood, double> _scores = Enum.GetValues<PetMood>().ToDictionary(m => m, _ => 0.0);
    private readonly HashSet<PetSignal> _held = [];
    private DateTimeOffset _last;
    private DateTimeOffset _since;

    public MoodEngine(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        _last = _since = time.GetUtcNow();
    }

    public PetMood Mood { get; private set; } = PetMood.Happy;

    public double Score(PetMood mood) => mood == PetMood.Happy ? Math.Max(Baseline, _scores[mood]) : _scores[mood];

    public void Push(PetSignal signal)
    {
        Advance();
        foreach (var (mood, amount) in Effect(signal))
        {
            _scores[mood] = Math.Min(1, _scores[mood] + amount);
        }

        Choose();
    }

    public void Hold(PetSignal signal, bool on)
    {
        Advance();
        if (on)
        {
            _held.Add(signal);
        }
        else
        {
            _held.Remove(signal);
        }
    }

    public bool IsHeld(PetSignal signal) => _held.Contains(signal);

    /// <summary>Applies decay and held signals up to now and returns the mood to show.</summary>
    public PetMood Tick()
    {
        Advance();
        Choose();
        return Mood;
    }

    /// <summary>Developer menu: show a mood now (it still decays like any other).</summary>
    public void Force(PetMood mood)
    {
        Advance();
        _scores[mood] = 1;
        Mood = mood;
        _since = _time.GetUtcNow();
    }

    private void Advance()
    {
        var now = _time.GetUtcNow();
        var seconds = Math.Clamp((now - _last).TotalSeconds, 0, 3600);
        _last = now;
        if (seconds <= 0)
        {
            return;
        }

        foreach (var mood in _scores.Keys.ToList())
        {
            _scores[mood] *= Math.Pow(0.5, seconds / HalfLife[mood]);
        }

        foreach (var signal in _held)
        {
            foreach (var (mood, perSecond) in Rate(signal))
            {
                _scores[mood] = Math.Min(1, _scores[mood] + (perSecond * seconds));
            }
        }
    }

    private void Choose()
    {
        var best = _scores.Keys.MaxBy(Score);
        if (best == Mood)
        {
            return;
        }

        var dwelled = _time.GetUtcNow() - _since >= MinDwell;
        var beats = Score(best) >= Threshold && Score(best) > Score(Mood) + Margin;
        var fading = Score(Mood) < Threshold && best == PetMood.Happy;
        if ((dwelled && beats) || (dwelled && fading))
        {
            Mood = best;
            _since = _time.GetUtcNow();
        }
    }

    private static IEnumerable<(PetMood, double)> Effect(PetSignal signal) => signal switch
    {
        PetSignal.Petted => [(PetMood.InLove, 0.25), (PetMood.Happy, 0.12)],
        PetSignal.TaskCompleted => [(PetMood.Happy, 0.6)],
        PetSignal.CursorNear or PetSignal.NewSong or PetSignal.NewDevice => [(PetMood.Curious, 0.55)],
        PetSignal.MusicStarted or PetSignal.AgentSuccess or PetSignal.Achievement => [(PetMood.Excited, 0.75)],
        PetSignal.Shaken => [(PetMood.Dizzy, 1.0)],
        _ => [],
    };

    // Ongoing signals build up over time (per second).
    private static IEnumerable<(PetMood, double)> Rate(PetSignal signal) => signal switch
    {
        PetSignal.Typing => [(PetMood.Focused, 0.06)],
        PetSignal.AgentWorking => [(PetMood.Focused, 0.04)],
        PetSignal.UserIdle => [(PetMood.Sleepy, 0.03)],
        PetSignal.LowBattery => [(PetMood.Sleepy, 0.025)],
        PetSignal.LateNight => [(PetMood.Sleepy, 0.015)],
        PetSignal.HighCpu => [(PetMood.Dizzy, 0.12)],
        _ => [],
    };
}
