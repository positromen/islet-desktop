using Microsoft.Extensions.Logging;

namespace Islet.Core.Activities;

public enum ActivityPriority
{
    /// <summary>Music, timers: may share a second slot beside the pill.</summary>
    Ambient,
    Low,
    Normal,
    High,

    /// <summary>Interrupts even during Do not disturb.</summary>
    Critical,
}

/// <summary>
/// Something that wants the island. <see cref="Duration"/> null = stays until dismissed; the
/// countdown starts when it first owns the island. Compact/Expanded carry module view models.
/// </summary>
public sealed record ActivityRequest(
    string Id,
    string Source,
    ActivityPriority Priority,
    string Title,
    string? Subtitle = null,
    string? Glyph = null,
    string? GlowColor = null,
    TimeSpan? Duration = null,
    string? CoalesceKey = null,
    string? Sound = null,
    object? Compact = null,
    object? Expanded = null,
    bool Busy = false,
    int AmbientRank = AmbientRanks.Readings,
    ActivityBanner? Banner = null);

/// <summary>
/// Which Ambient item gets the slot beside the pill when several want it: the highest rank, then
/// the newest. A running timer beats a meeting countdown, which beats live system readings.
/// </summary>
public static class AmbientRanks
{
    public const int Idle = -10;
    public const int Readings = 0;
    public const int Music = 10;
    public const int Countdown = 20;
    public const int Timer = 30;
}

/// <summary>AGT-05: the spinner a busy activity shows in place of its glyph, stepped about ten times a second.</summary>
public static class Spinner
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private static readonly string[] Frames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];

    public static int Count => Frames.Length;

    public static string Frame(int step) => Frames[((step % Frames.Length) + Frames.Length) % Frames.Length];
}

/// <summary>What the island shows: the owner of the pill and the ambient item beside it.</summary>
public sealed record ActivitySnapshot(ActivityRequest? Owner, ActivityRequest? Ambient, int Queued);

public interface IActivityEngine
{
    ActivitySnapshot Current { get; }

    bool DoNotDisturb { get; set; }

    void Post(ActivityRequest request);

    void Dismiss(string id);

    /// <summary>Raised on any thread; marshal to the UI before touching views.</summary>
    event EventHandler<ActivitySnapshot>? Changed;
}

/// <summary>Activity engine (SPEC §3.3). Thread-safe; time comes from <see cref="TimeProvider"/>.</summary>
public sealed class ActivityEngine : IActivityEngine, IDisposable
{
    public const int QueueCap = 20;
    public static readonly TimeSpan MinimumOnScreen = TimeSpan.FromSeconds(1.5);

    private readonly Lock _gate = new();
    private readonly List<Entry> _items = [];
    private readonly TimeProvider _time;
    private readonly ILogger<ActivityEngine> _logger;
    private readonly ITimer _timer;
    private long _sequence;
    private Entry? _owner;
    private bool _doNotDisturb;

    public ActivityEngine(TimeProvider time, ILogger<ActivityEngine> logger)
    {
        _time = time;
        _logger = logger;
        _timer = time.CreateTimer(_ => Evaluate(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Current = new ActivitySnapshot(null, null, 0);
    }

    public event EventHandler<ActivitySnapshot>? Changed;

    public ActivitySnapshot Current { get; private set; }

    public bool DoNotDisturb
    {
        get => _doNotDisturb;
        set
        {
            _doNotDisturb = value;
            Evaluate();
        }
    }

    public void Post(ActivityRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        bool added;
        lock (_gate)
        {
            var existing = _items.FindIndex(e => e.Request.Id == request.Id
                || (request.CoalesceKey is not null && e.Request.CoalesceKey == request.CoalesceKey));
            added = existing < 0;
            if (!added)
            {
                // Coalesce: new content, keep its place and its shown time.
                var old = _items[existing];
                _items[existing] = old with { Request = request };
                if (ReferenceEquals(_owner, old))
                {
                    _owner = _items[existing];
                }
            }
            else
            {
                _items.Add(new Entry(request, ++_sequence, null));
                Trim();
            }
        }

        // Only new items: a countdown updating its text every second would flood the log.
        if (added)
        {
            _logger.LogDebug("Activity posted {Id} from {Source} ({Priority})", request.Id, request.Source, request.Priority);
        }

        Evaluate();
    }

    public void Dismiss(string id)
    {
        lock (_gate)
        {
            _items.RemoveAll(e => e.Request.Id == id);
        }

        Evaluate();
    }

    public void Dispose() => _timer.Dispose();

    private void Trim()
    {
        while (_items.Count > QueueCap)
        {
            var victim = _items.Where(e => e.Request.Priority == ActivityPriority.Low && !ReferenceEquals(e, _owner)).MinBy(e => e.Sequence)
                ?? _items.Where(e => !ReferenceEquals(e, _owner)).OrderBy(e => e.Request.Priority).ThenBy(e => e.Sequence).First();
            _items.Remove(victim);
        }
    }

    private void Evaluate()
    {
        ActivitySnapshot snapshot;
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            DateTimeOffset? nextCheck = null;

            // Expire timed items that have had their time on screen.
            _items.RemoveAll(e => e.ShownAt is { } shown && e.Request.Duration is { } d && now - shown >= d);
            if (_owner is not null && !_items.Contains(_owner))
            {
                _owner = null;
            }

            var candidate = _items
                .Where(e => e.Request.Priority != ActivityPriority.Ambient)
                .Where(e => !_doNotDisturb || e.Request.Priority == ActivityPriority.Critical)
                .OrderByDescending(e => e.Request.Priority)
                .ThenByDescending(e => e.Sequence)
                .FirstOrDefault();

            if (candidate is not null && !ReferenceEquals(candidate, _owner))
            {
                var keepOwner = _owner is not null
                    && candidate.Request.Priority != ActivityPriority.Critical
                    && _owner.ShownAt is { } ownerShown
                    && now - ownerShown < MinimumOnScreen
                    && (!_doNotDisturb || _owner.Request.Priority == ActivityPriority.Critical);
                if (keepOwner)
                {
                    nextCheck = _owner!.ShownAt!.Value + MinimumOnScreen;
                }
                else
                {
                    _owner = Show(candidate, now);
                }
            }
            else if (candidate is null)
            {
                _owner = null;
            }

            if (_owner?.Request.Duration is { } duration && _owner.ShownAt is { } shownAt)
            {
                var expiry = shownAt + duration;
                nextCheck = nextCheck is null || expiry < nextCheck ? expiry : nextCheck;
            }

            var ambient = _items
                .Where(e => e.Request.Priority == ActivityPriority.Ambient)
                .OrderByDescending(e => e.Request.AmbientRank)
                .ThenByDescending(e => e.Sequence)
                .FirstOrDefault();
            if (ambient is not null && ambient.ShownAt is null)
            {
                ambient = Show(ambient, now);
            }

            if (ambient?.Request.Duration is { } ambientDuration && ambient.ShownAt is { } ambientShown)
            {
                var expiry = ambientShown + ambientDuration;
                nextCheck = nextCheck is null || expiry < nextCheck ? expiry : nextCheck;
            }

            var dueIn = nextCheck is { } at ? at - now : Timeout.InfiniteTimeSpan;
            _timer.Change(dueIn < TimeSpan.Zero && dueIn != Timeout.InfiniteTimeSpan ? TimeSpan.Zero : dueIn, Timeout.InfiniteTimeSpan);

            snapshot = new ActivitySnapshot(_owner?.Request, ambient?.Request, _items.Count);
            if (snapshot == Current)
            {
                return;
            }

            Current = snapshot;
        }

        Changed?.Invoke(this, snapshot);
    }

    private Entry Show(Entry entry, DateTimeOffset now)
    {
        if (entry.ShownAt is not null)
        {
            return entry;
        }

        var shown = entry with { ShownAt = now };
        _items[_items.IndexOf(entry)] = shown;
        return shown;
    }

    private sealed record Entry(ActivityRequest Request, long Sequence, DateTimeOffset? ShownAt);
}
