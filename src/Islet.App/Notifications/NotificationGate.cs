using Islet.Core.Activities;
using Islet.Core.History;
using Islet.Core.Notifications;
using Islet.Core.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Islet.App.Notifications;

/// <summary>
/// ACT-12/14/15/16: the activity engine as every producer sees it. Each request passes through
/// <see cref="NotificationPolicy"/> (per-source on/off, priority mapping, keyword mute, sounds)
/// before it reaches the engine, so the owner's rules apply everywhere without each producer knowing.
/// - Quiet hours switch the engine into Do not disturb at their start and back at their end,
///   alongside the owner's own Do not disturb toggle.
/// - A banner's sound plays once, not on every update of the same banner, and each banner is
///   recorded once in the unified history (PLT-10).
/// </summary>
public sealed class NotificationGate : IActivityEngine, IDisposable
{
    private readonly ActivityEngine _inner;
    private readonly ISettingsService _settings;
    private readonly NotificationSounds _sounds;
    private readonly ActivityHistory _history;
    private readonly TimeProvider _time;
    private readonly ILogger<NotificationGate> _logger;
    private readonly ITimer _quietTimer;
    private readonly HashSet<string> _seen = [];
    private readonly Lock _gate = new();
    private bool _ownerDnd;
    private bool _quiet;

    public NotificationGate(ActivityEngine inner, ISettingsService settings, NotificationSounds sounds, ActivityHistory history, TimeProvider time, ILogger<NotificationGate> logger)
    {
        _inner = inner;
        _settings = settings;
        _sounds = sounds;
        _history = history;
        _time = time;
        _logger = logger;
        _quietTimer = time.CreateTimer(_ => SyncQuietHours(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _settings.Changed += OnSettingsChanged;
        SyncQuietHours();
    }

    public event EventHandler<ActivitySnapshot>? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    public ActivitySnapshot Current => _inner.Current;

    /// <summary>The owner's own Do not disturb (the Focus tile). Quiet hours add to it without changing it.</summary>
    public bool DoNotDisturb
    {
        get => _ownerDnd;
        set
        {
            _ownerDnd = value;
            _inner.DoNotDisturb = _ownerDnd || _quiet;
        }
    }

    /// <summary>True while quiet hours are on.</summary>
    public bool QuietHoursNow => _quiet;

    public void Post(ActivityRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var decision = NotificationPolicy.Apply(request, _settings.Current.Notifications.Normalized(), _ownerDnd || _quiet);
        if (decision.Request is not { } allowed)
        {
            _logger.LogDebug("Banner from {Source} not shown ({Reason})", request.Source, decision.DroppedBecause);
            return;
        }

        _inner.Post(allowed);
        if (!FirstSeen(allowed.Id))
        {
            return;
        }

        if (decision.Sound is { } sound)
        {
            _sounds.Play(sound, decision.Volume);
        }

        if (ActivityHistory.ShouldRecord(allowed))
        {
            _ = Task.Run(() => Record(allowed));
        }
    }

    public void Dismiss(string id)
    {
        lock (_gate)
        {
            _seen.Remove(id);
        }

        _inner.Dismiss(id);
    }

    /// <summary>A sound without a banner (an agent waiting for input), under the same rules.</summary>
    public void PlaySound(string source, string sound, ActivityPriority priority)
    {
        var (resolved, volume) = NotificationPolicy.Sound(source, sound, priority, _settings.Current.Notifications.Normalized(), _ownerDnd || _quiet);
        if (resolved is not null)
        {
            _sounds.Play(resolved, volume);
        }
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _quietTimer.Dispose();
    }

    private void Record(ActivityRequest request)
    {
        try
        {
            _history.Record(request);
        }
        catch (SqliteException ex)
        {
            _logger.LogWarning(ex, "A banner couldn't be added to the history");
        }
    }

    private bool FirstSeen(string id)
    {
        lock (_gate)
        {
            // Ids of finished banners drop out of the engine; keep the set small.
            if (_seen.Count > 200)
            {
                _seen.Clear();
            }

            return _seen.Add(id);
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (!Equals(e.Current.Notifications.QuietHours, e.Previous.Notifications.QuietHours))
        {
            SyncQuietHours();
        }
    }

    private void SyncQuietHours()
    {
        var hours = _settings.Current.Notifications.Normalized().QuietHours;
        var local = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), TimeZoneInfo.Local);
        var quiet = NotificationPolicy.InQuietHours(hours, TimeOnly.FromDateTime(local.DateTime));
        if (quiet != _quiet)
        {
            _quiet = quiet;
            _logger.LogInformation("Quiet hours {State}", quiet ? "started: only Critical shows" : "ended");
        }

        _inner.DoNotDisturb = _ownerDnd || _quiet;
        var next = NotificationPolicy.NextQuietChange(hours, local);
        _quietTimer.Change(next is { } at ? at - local + TimeSpan.FromSeconds(1) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }
}
