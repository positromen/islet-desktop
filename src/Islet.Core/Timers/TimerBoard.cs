using System.Globalization;
using System.Text.Json.Serialization;

namespace Islet.Core.Timers;

/// <summary>
/// One countdown timer. Running: <see cref="EndsAt"/> is set. Paused: <see cref="PausedLeft"/>
/// holds what was left. Storing the end time (not a tick count) is what lets a timer survive a
/// restart and still fire on time.
/// </summary>
public sealed record CountdownTimer(string Id, string Label, TimeSpan Length, DateTimeOffset? EndsAt, TimeSpan? PausedLeft)
{
    public bool Paused => PausedLeft is not null;

    public TimeSpan Left(DateTimeOffset now) => PausedLeft ?? (EndsAt is { } end && end > now ? end - now : TimeSpan.Zero);

    public bool IsDue(DateTimeOffset now) => !Paused && EndsAt is { } end && end <= now;
}

/// <summary>A stopwatch: running since <see cref="StartedAt"/> on top of <see cref="Banked"/>, with laps.</summary>
public sealed record Stopwatch(DateTimeOffset? StartedAt, TimeSpan Banked, IReadOnlyList<TimeSpan> Laps)
{
    public static Stopwatch Zero { get; } = new(null, TimeSpan.Zero, []);

    [JsonIgnore]
    public bool Running => StartedAt is not null;

    public TimeSpan Elapsed(DateTimeOffset now) => Banked + (StartedAt is { } start && now > start ? now - start : TimeSpan.Zero);
}

/// <summary>Everything the Timers page shows, as one value that is saved after each change.</summary>
public sealed record TimerBoardState(IReadOnlyList<CountdownTimer> Timers, Stopwatch Stopwatch)
{
    public static TimerBoardState Empty { get; } = new([], Stopwatch.Zero);
}

/// <summary>
/// ACT-02: quick timers and a stopwatch, as pure state changes on <see cref="TimerBoardState"/>.
/// Up to 10 timers; lengths from 1 second to 24 hours.
/// </summary>
public static class TimerBoard
{
    public const int MaxTimers = 10;
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(24);
    public static readonly IReadOnlyList<TimeSpan> Quick = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(25)];

    public static TimerBoardState Start(TimerBoardState state, TimeSpan length, string? label, DateTimeOffset now, string id)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (length <= TimeSpan.Zero || state.Timers.Count >= MaxTimers)
        {
            return state;
        }

        length = length > MaxLength ? MaxLength : length;
        var name = string.IsNullOrWhiteSpace(label) ? Format(length) + " timer" : label.Trim();
        return state with { Timers = [.. state.Timers, new CountdownTimer(id, name, length, now + length, null)] };
    }

    public static TimerBoardState Pause(TimerBoardState state, string id, DateTimeOffset now) =>
        Change(state, id, t => t.Paused || t.EndsAt is null ? t : t with { PausedLeft = t.Left(now), EndsAt = null });

    public static TimerBoardState Resume(TimerBoardState state, string id, DateTimeOffset now) =>
        Change(state, id, t => t.PausedLeft is { } left ? t with { EndsAt = now + left, PausedLeft = null } : t);

    /// <summary>+1 min: on a running or paused timer it adds a minute; on a finished one it restarts it for a minute.</summary>
    public static TimerBoardState AddMinute(TimerBoardState state, string id, DateTimeOffset now) =>
        Change(state, id, t => t.PausedLeft is { } left ? t with { PausedLeft = left + TimeSpan.FromMinutes(1) }
            : t with { EndsAt = (t.EndsAt is { } end && end > now ? end : now) + TimeSpan.FromMinutes(1) });

    public static TimerBoardState Remove(TimerBoardState state, string id)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state with { Timers = [.. state.Timers.Where(t => t.Id != id)] };
    }

    /// <summary>The timers that have run out, and the board without them.</summary>
    public static (TimerBoardState State, IReadOnlyList<CountdownTimer> Done) TakeDue(TimerBoardState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        var done = state.Timers.Where(t => t.IsDue(now)).ToList();
        return done.Count == 0 ? (state, done) : (state with { Timers = [.. state.Timers.Where(t => !t.IsDue(now))] }, done);
    }

    /// <summary>The running timer that ends first: the one beside the pill.</summary>
    public static CountdownTimer? Soonest(TimerBoardState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Timers.Where(t => !t.Paused && !t.IsDue(now)).MinBy(t => t.EndsAt);
    }

    public static TimerBoardState StartStopwatch(TimerBoardState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Stopwatch.Running ? state : state with { Stopwatch = state.Stopwatch with { StartedAt = now } };
    }

    public static TimerBoardState StopStopwatch(TimerBoardState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Stopwatch.Running ? state with { Stopwatch = state.Stopwatch with { Banked = state.Stopwatch.Elapsed(now), StartedAt = null } } : state;
    }

    /// <summary>Records the time since the last lap (or the start). Up to 99 laps.</summary>
    public static TimerBoardState Lap(TimerBoardState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        var sw = state.Stopwatch;
        if (!sw.Running || sw.Laps.Count >= 99)
        {
            return state;
        }

        var split = sw.Elapsed(now) - sw.Laps.Aggregate(TimeSpan.Zero, (a, b) => a + b);
        return state with { Stopwatch = sw with { Laps = [.. sw.Laps, split] } };
    }

    public static TimerBoardState ResetStopwatch(TimerBoardState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state with { Stopwatch = Stopwatch.Zero };
    }

    /// <summary>"4:59", "1:02:03"; seconds are rounded up so a fresh 5 min timer reads 5:00.</summary>
    public static string Clock(TimeSpan left)
    {
        var total = (long)Math.Ceiling(Math.Max(0, left.TotalSeconds));
        var (h, m, s) = (total / 3600, total / 60 % 60, total % 60);
        return h > 0 ? string.Create(CultureInfo.InvariantCulture, $"{h}:{m:00}:{s:00}") : string.Create(CultureInfo.InvariantCulture, $"{m}:{s:00}");
    }

    /// <summary>The stopwatch rounds down: "1:23.4" on the Timers page, "1:23" beside the pill.</summary>
    public static string StopwatchClock(TimeSpan elapsed, bool tenths = true)
    {
        var count = (long)Math.Floor(Math.Max(0, elapsed.TotalSeconds) * 10);
        var (h, m, s, t) = (count / 36000, count / 600 % 60, count / 10 % 60, count % 10);
        var clock = h > 0 ? string.Create(CultureInfo.InvariantCulture, $"{h}:{m:00}:{s:00}") : string.Create(CultureInfo.InvariantCulture, $"{m}:{s:00}");
        return tenths ? string.Create(CultureInfo.InvariantCulture, $"{clock}.{t}") : clock;
    }

    /// <summary>"5 min", "1 h 30 min", "45 s".</summary>
    public static string Format(TimeSpan length) => length switch
    {
        { TotalMinutes: < 1 } => $"{(int)length.TotalSeconds} s",
        { TotalHours: < 1 } => $"{(int)length.TotalMinutes} min",
        _ when length.Minutes == 0 => $"{(int)length.TotalHours} h",
        _ => $"{(int)length.TotalHours} h {length.Minutes} min",
    };

    private static TimerBoardState Change(TimerBoardState state, string id, Func<CountdownTimer, CountdownTimer> change)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state with { Timers = [.. state.Timers.Select(t => t.Id == id ? change(t) : t)] };
    }
}
