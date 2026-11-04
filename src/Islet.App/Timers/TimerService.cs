using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Islet.Core.Activities;
using Islet.Core.Timers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Islet.App.Timers;

/// <summary>
/// ACT-02: quick timers and a stopwatch. The board is saved after every change, so timers survive
/// collapse and restarts. A timer that ran out while Islet was closed fires when Islet starts.
/// The soonest timer (or a running stopwatch) counts down beside the pill. The 1 s tick runs only
/// while something is running. A finished timer raises a High alert with a sound.
/// </summary>
public sealed class TimerService(TimerStore store, IActivityEngine activities, TimeProvider time, ILogger<TimerService> logger) : IDisposable
{
    public const string AmbientId = "timer.ambient";
    public const string DonePrefix = "timer.done.";
    public const string Glyph = "";

    private DispatcherTimer? _tick;
    private string? _ambientText;

    /// <summary>Raised on the UI thread after every change and every second while running.</summary>
    public event EventHandler? Changed;

    public TimerBoardState State { get; private set; } = TimerBoardState.Empty;

    public DateTimeOffset Now => time.GetUtcNow();

    public void Start()
    {
        try
        {
            State = store.Load();
        }
        catch (SqliteException ex)
        {
            logger.LogWarning(ex, "Timers couldn't be loaded");
        }

        _tick = new DispatcherTimer(DispatcherPriority.Normal, Application.Current.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => Tick();
        if (State.Timers.Count > 0 || State.Stopwatch.Running)
        {
            logger.LogInformation("Timers restored: {Timers} timers, stopwatch {Stopwatch}", State.Timers.Count, State.Stopwatch.Running ? "running" : "stopped");
        }

        Tick();
    }

    public void Dispose() => _tick?.Stop();

    public void StartTimer(TimeSpan length, string? label = null)
    {
        Apply(TimerBoard.Start(State, length, label, Now, Guid.NewGuid().ToString("N")[..10]));
        logger.LogInformation("Timer started: {Length}", TimerBoard.Format(length));
    }

    public void Pause(string id) => Apply(TimerBoard.Pause(State, id, Now));

    public void Resume(string id) => Apply(TimerBoard.Resume(State, id, Now));

    public void AddMinute(string id) => Apply(TimerBoard.AddMinute(State, id, Now));

    public void Cancel(string id)
    {
        Apply(TimerBoard.Remove(State, id));
        activities.Dismiss(DonePrefix + id);
    }

    public void ToggleStopwatch() => Apply(State.Stopwatch.Running ? TimerBoard.StopStopwatch(State, Now) : TimerBoard.StartStopwatch(State, Now));

    public void Lap() => Apply(TimerBoard.Lap(State, Now));

    public void ResetStopwatch() => Apply(TimerBoard.ResetStopwatch(State));

    private void Apply(TimerBoardState state)
    {
        if (ReferenceEquals(state, State))
        {
            return;
        }

        State = state;
        Save();
        Tick();
    }

    private void Save()
    {
        try
        {
            store.Save(State);
        }
        catch (SqliteException ex)
        {
            logger.LogWarning(ex, "Timers couldn't be saved");
        }
    }

    private void Tick()
    {
        var now = Now;
        var (rest, done) = TimerBoard.TakeDue(State, now);
        if (done.Count > 0)
        {
            State = rest;
            Save();
            foreach (var timer in done)
            {
                Ring(timer, now);
            }
        }

        UpdateAmbient(now);
        var running = State.Timers.Any(t => !t.Paused) || State.Stopwatch.Running;
        if (running && _tick is { IsEnabled: false })
        {
            _tick.Start();
        }
        else if (!running)
        {
            _tick?.Stop();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Ring(CountdownTimer timer, DateTimeOffset now)
    {
        // More than a few seconds late means Islet wasn't running when it ended.
        var late = timer.EndsAt is { } end && now - end > TimeSpan.FromSeconds(5);
        var subtitle = late
            ? $"Ended at {timer.EndsAt!.Value.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)} while Islet was closed"
            : TimerBoard.Format(timer.Length);
        activities.Post(new ActivityRequest(
            DonePrefix + timer.Id,
            "timer",
            ActivityPriority.High,
            $"{timer.Label} · time's up",
            subtitle,
            Glyph,
            "#FFB020",
            TimeSpan.FromSeconds(late ? 8 : 20),
            Sound: "timer"));
        if (!late)
        {
            System.Media.SystemSounds.Exclamation.Play();
        }

        logger.LogInformation("Timer finished: {Length}{Late}", TimerBoard.Format(timer.Length), late ? " (while closed)" : string.Empty);
    }

    private void UpdateAmbient(DateTimeOffset now)
    {
        string? text = null;
        if (TimerBoard.Soonest(State, now) is { } soonest)
        {
            text = $"{soonest.Label} {TimerBoard.Clock(soonest.Left(now))}";
        }
        else if (State.Stopwatch.Running)
        {
            text = $"Stopwatch {TimerBoard.StopwatchClock(State.Stopwatch.Elapsed(now), tenths: false)}";
        }

        if (text == _ambientText)
        {
            return;
        }

        _ambientText = text;
        if (text is null)
        {
            activities.Dismiss(AmbientId);
            return;
        }

        activities.Post(new ActivityRequest(AmbientId, "timer", ActivityPriority.Ambient, text, null, Glyph, Duration: null, CoalesceKey: AmbientId, AmbientRank: AmbientRanks.Timer));
    }
}
