using System.Windows;
using Islet.App.Controls;
using Islet.Core.Calendar;
using Islet.Core.Controls;
using Islet.Core.Secrets;
using Islet.Core.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Calendar;

/// <summary>A feed's last fetch: when, and what went wrong if anything (never its address).</summary>
public sealed record FeedStatus(string FeedId, DateTimeOffset? FetchedAt, string? Problem);

/// <summary>
/// CAL-02: keeps the agenda. Checks the owner's calendars every few minutes (the setting, 2 by the
/// owner's choice), when the network comes back and when the PC resumes (never while offline). Google's
/// holiday calendars, hundreds of KB with no ETag and rarely changed, are checked every 6 hours. It caches each feed for offline use and
/// keeps a parsed three-month window (last month to next month) for the views. Feed addresses come
/// from Credential Manager and are never logged.
/// </summary>
public sealed class CalendarService(
    ISettingsService settings,
    ISecretStore secrets,
    CalendarStore store,
    FeedFetcher fetcher,
    ConnectivityControls network,
    TimeProvider time,
    ILogger<CalendarService> logger) : IDisposable
{
    private TimeSpan Every => TimeSpan.FromMinutes(settings.Current.Calendar.Normalized().RefreshMinutes);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Parsed> _parsed = [];
    private readonly Dictionary<string, FeedStatus> _status = [];
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private IReadOnlyList<AgendaItem> _window = [];
    private DateTimeOffset _windowStart;
    private DateTimeOffset _windowEnd;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;
    private volatile bool _again;
    private volatile bool _forceAll;
    private ITimer? _timer;

    /// <summary>Raised on the UI thread when the agenda or a feed's status changes.</summary>
    public event EventHandler? Changed;

    public static TimeZoneInfo Zone => TimeZoneInfo.Local;

    public IReadOnlyList<CalendarFeed> Feeds => settings.Current.Calendar.Normalized().Feeds;

    public void Start()
    {
        network.Changed += OnNetworkChanged;
        settings.Changed += OnSettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        _timer = time.CreateTimer(_ => _ = RefreshAsync(), null, TimeSpan.FromSeconds(5), Every);
    }

    public void Dispose()
    {
        network.Changed -= OnNetworkChanged;
        settings.Changed -= OnSettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _timer?.Dispose();
        _refreshing.Dispose();
    }

    public FeedStatus? Status(string feedId)
    {
        lock (_gate)
        {
            return _status.GetValueOrDefault(feedId);
        }
    }

    /// <summary>Agenda items overlapping [from, to): from the window when it covers the range, otherwise parsed on demand.</summary>
    public async Task<IReadOnlyList<AgendaItem>> RangeAsync(DateTimeOffset from, DateTimeOffset to)
    {
        lock (_gate)
        {
            if (from >= _windowStart && to <= _windowEnd)
            {
                return [.. _window.Where(i => i.Start < to && (i.End > from || i.Start >= from))];
            }
        }

        return await Task.Run(() => Build(from, to, reuse: false)).ConfigureAwait(true);
    }

    /// <summary>Checks the address works, then keeps it in Credential Manager and the feed in settings. Returns a problem, or null.</summary>
    public async Task<string?> AddFeedAsync(string name, string address)
    {
        if (FeedAddress.Normalize(address) is not { } url)
        {
            return "Paste the calendar's https or webcal address (Google: Settings → Integrate calendar → Secret address in iCal format).";
        }

        if (Feeds.Count >= CalendarSettings.MaxFeeds)
        {
            return $"Islet keeps up to {CalendarSettings.MaxFeeds} calendars.";
        }

        var fetch = await fetcher.FetchAsync(url, null, null, CancellationToken.None).ConfigureAwait(true);
        if (fetch.Result != FeedFetchResult.Updated || fetch.Ics is null)
        {
            return fetch.Problem ?? "The calendar couldn't be downloaded.";
        }

        try
        {
            _ = IcsReader.Read(fetch.Ics, null, time.GetUtcNow(), time.GetUtcNow().AddDays(1), Zone);
        }
        catch (FormatException)
        {
            return "That address doesn't return a calendar Islet can read.";
        }

        var feed = new CalendarFeed { Id = Guid.NewGuid().ToString("N")[..12], Name = string.IsNullOrWhiteSpace(name) ? "Calendar" : name.Trim() };
        try
        {
            secrets.Set(feed.SecretName, url.ToString());
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            logger.LogWarning(ex, "Calendar {Name}: Credential Manager refused the address", feed.Name);
            return "Windows Credential Manager couldn't store the address, so the calendar wasn't added.";
        }

        store.SaveCache(new CachedFeed(feed.Id, fetch.Ics, fetch.ETag, fetch.LastModified, time.GetUtcNow()));
        SetStatus(new FeedStatus(feed.Id, time.GetUtcNow(), null));

        // The settings change rebuilds the agenda (OnSettingsChanged).
        settings.Update(s => s with { Calendar = s.Calendar with { Feeds = [.. s.Calendar.Feeds, feed] } });
        logger.LogInformation("Calendar feed added: {Name}", feed.Name);
        return null;
    }

    public void RemoveFeed(string feedId)
    {
        var feed = Feeds.FirstOrDefault(f => f.Id == feedId);
        if (feed is null)
        {
            return;
        }

        secrets.Delete(feed.SecretName);
        store.RemoveCache(feedId);
        settings.Update(s => s with { Calendar = s.Calendar with { Feeds = [.. s.Calendar.Feeds.Where(f => f.Id != feedId)] } });
        lock (_gate)
        {
            _parsed.Remove(feedId);
            _status.Remove(feedId);
        }

        logger.LogInformation("Calendar feed removed: {Name}", feed.Name);
    }

    public void AddLocal(LocalEvent e)
    {
        store.AddLocal(e);
        _ = RefreshAsync(fetch: false);
    }

    public void RemoveLocal(string id)
    {
        if (store.RemoveLocal(id))
        {
            _ = RefreshAsync(fetch: false);
        }
    }

    /// <summary>The owner's Refresh now: downloads every calendar, holidays too, even if one was just checked.</summary>
    public Task RefreshNowAsync()
    {
        _lastRefresh = DateTimeOffset.MinValue;
        _forceAll = true;
        return RefreshAsync();
    }

    /// <summary>Downloads changed feeds (unless offline or <paramref name="fetch"/> is false), then rebuilds the window.</summary>
    public async Task RefreshAsync(bool fetch = true)
    {
        if (!await _refreshing.WaitAsync(0).ConfigureAwait(false))
        {
            // One is running; it rebuilds once more when done, so this change isn't lost.
            _again = true;
            return;
        }

        try
        {
            // Start-up raises "online" and the first timer tick together: one download is enough.
            if (fetch && network.Network.Level != NetworkLevel.Offline && time.GetUtcNow() - _lastRefresh >= TimeSpan.FromMinutes(1))
            {
                _lastRefresh = time.GetUtcNow();
                var force = _forceAll;
                _forceAll = false;
                foreach (var feed in Feeds.Where(f => f.Enabled))
                {
                    await FetchAsync(feed, force).ConfigureAwait(false);
                }
            }

            var (start, end) = WindowFor(time.GetUtcNow());
            var items = Build(start, end, reuse: true);
            lock (_gate)
            {
                _window = items;
                _windowStart = start;
                _windowEnd = end;
            }

            RaiseChanged();
        }
        catch (SqliteException ex)
        {
            logger.LogWarning(ex, "Calendar refresh couldn't use the database");
        }
        finally
        {
            _refreshing.Release();
        }

        if (_again)
        {
            _again = false;
            await RefreshAsync(fetch: false).ConfigureAwait(false);
        }
    }

    private async Task FetchAsync(CalendarFeed feed, bool force)
    {
        string? address;
        try
        {
            address = secrets.Get(feed.SecretName);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            logger.LogWarning(ex, "Calendar {Name}: its address couldn't be read from Credential Manager", feed.Name);
            address = null;
        }

        if (FeedAddress.Normalize(address) is not { } url)
        {
            SetStatus(new FeedStatus(feed.Id, null, "Its address is missing. Remove the calendar and add it again."));
            return;
        }

        var cached = store.Cached(feed.Id);
        if (!force && cached is not null && FeedAddress.IsHolidayCalendar(url) && time.GetUtcNow() - cached.FetchedAt < FeedAddress.HolidayRefresh)
        {
            // Unchanged for months at a time: no need to download 200 KB every few minutes.
            SetStatus(new FeedStatus(feed.Id, cached.FetchedAt, null));
            return;
        }

        var result = await fetcher.FetchAsync(url, cached?.ETag, cached?.LastModified, CancellationToken.None).ConfigureAwait(false);
        var now = time.GetUtcNow();
        switch (result.Result)
        {
            case FeedFetchResult.Updated when result.Ics is not null:
                store.SaveCache(new CachedFeed(feed.Id, result.Ics, result.ETag, result.LastModified, now));
                lock (_gate)
                {
                    _parsed.Remove(feed.Id);
                }

                SetStatus(new FeedStatus(feed.Id, now, null));
                logger.LogDebug("Calendar {Name}: updated", feed.Name);
                break;
            case FeedFetchResult.NotModified:
                store.Touch(feed.Id, now);
                SetStatus(new FeedStatus(feed.Id, now, null));
                break;
            default:
                SetStatus(new FeedStatus(feed.Id, cached?.FetchedAt, result.Problem));
                logger.LogWarning("Calendar {Name}: {Problem}", feed.Name, result.Problem);
                break;
        }
    }

    private List<AgendaItem> Build(DateTimeOffset from, DateTimeOffset to, bool reuse)
    {
        var items = new List<AgendaItem>(store.Local(from, to));
        foreach (var feed in Feeds.Where(f => f.Enabled))
        {
            items.AddRange(FeedItems(feed, from, to, reuse));
        }

        return [.. items.OrderBy(i => i.Start).ThenBy(i => i.Title, StringComparer.CurrentCulture)];
    }

    private IReadOnlyList<AgendaItem> FeedItems(CalendarFeed feed, DateTimeOffset from, DateTimeOffset to, bool reuse)
    {
        lock (_gate)
        {
            if (reuse && _parsed.TryGetValue(feed.Id, out var parsed) && parsed.From == from && parsed.To == to)
            {
                return parsed.Items;
            }
        }

        if (store.Cached(feed.Id) is not { } cached)
        {
            return [];
        }

        try
        {
            var items = IcsReader.Read(cached.Ics, feed.Id, from, to, Zone);
            if (reuse)
            {
                lock (_gate)
                {
                    _parsed[feed.Id] = new Parsed(from, to, items);
                }
            }

            return items;
        }
        catch (FormatException ex)
        {
            logger.LogWarning(ex, "Calendar {Name}: the cached copy couldn't be read", feed.Name);
            SetStatus(new FeedStatus(feed.Id, cached.FetchedAt, "The calendar's data couldn't be read."));
            return [];
        }
    }

    /// <summary>From the first of last month to the first of the month after next, local time.</summary>
    private static (DateTimeOffset Start, DateTimeOffset End) WindowFor(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        return (AgendaItem.Midnight(month.AddMonths(-1), Zone), AgendaItem.Midnight(month.AddMonths(2), Zone));
    }

    private void SetStatus(FeedStatus status)
    {
        lock (_gate)
        {
            _status[status.FeedId] = status;
        }
    }

    private void RaiseChanged() => Application.Current?.Dispatcher.BeginInvoke(() => Changed?.Invoke(this, EventArgs.Empty));

    private void OnNetworkChanged(object? sender, NetworkState state)
    {
        if (state.Level == NetworkLevel.Online)
        {
            _ = RefreshAsync();
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Calendar != e.Previous.Calendar)
        {
            if (e.Current.Calendar.RefreshMinutes != e.Previous.Calendar.RefreshMinutes)
            {
                _timer?.Change(Every, Every);
            }

            _ = RefreshAsync(fetch: false);
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _ = RefreshAsync();
        }
    }

    private sealed record Parsed(DateTimeOffset From, DateTimeOffset To, IReadOnlyList<AgendaItem> Items);
}
