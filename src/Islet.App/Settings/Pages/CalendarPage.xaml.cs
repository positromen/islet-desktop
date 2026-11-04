using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Islet.App.Calendar;
using Islet.Core.Calendar;
using Islet.Core.Settings;
using Microsoft.Data.Sqlite;

namespace Islet.App.Settings.Pages;

public sealed partial class CalendarPage : Page, IDisposable
{
    private readonly CalendarSettingsViewModel _viewModel;

    public CalendarPage(CalendarService calendar, ISettingsService settings)
    {
        _viewModel = new CalendarSettingsViewModel(calendar, settings);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

public sealed record FeedRow(string Id, string Name, string Status)
{
    public string RemoveName => $"Remove {Name}";

    // A list item's automation name is its ToString(): screen readers read this.
    public override string ToString() => $"{Name}, {Status}";
}

public sealed record LocalEventRow(string Id, string Title, string When)
{
    public string RemoveName => $"Remove {Title}";

    public override string ToString() => $"{Title}, {When}";
}

/// <summary>
/// Calendars (ICS feeds kept in Credential Manager), meetings added by hand, and the countdown lead.
/// The address box is cleared as soon as a feed is added, so the secret doesn't sit on screen.
/// </summary>
public sealed partial class CalendarSettingsViewModel : ObservableObject, IDisposable
{
    private readonly CalendarService _calendar;
    private readonly ISettingsService _settings;

    public CalendarSettingsViewModel(CalendarService calendar, ISettingsService settings)
    {
        _calendar = calendar;
        _settings = settings;
        // Setting the current value back is a no-op: settings ignore an update that changes nothing.
        CountdownMinutes = settings.Current.Calendar.Normalized().CountdownMinutes.ToString(CultureInfo.InvariantCulture);
        RefreshMinutes = settings.Current.Calendar.Normalized().RefreshMinutes.ToString(CultureInfo.InvariantCulture);
        EventDate = DateTime.Today;
        _calendar.Changed += OnCalendarChanged;
        Refresh();
    }

    public ObservableCollection<FeedRow> Feeds { get; } = [];

    public ObservableCollection<LocalEventRow> LocalEvents { get; } = [];

    [ObservableProperty]
    public partial string FeedName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FeedAddress { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FeedStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EventTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTime? EventDate { get; set; }

    [ObservableProperty]
    public partial string EventTime { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? EventMinutes { get; set; } = "30";

    [ObservableProperty]
    public partial string EventLink { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EventStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? CountdownMinutes { get; set; }

    [ObservableProperty]
    public partial string? RefreshMinutes { get; set; }

    public void Dispose() => _calendar.Changed -= OnCalendarChanged;

    partial void OnCountdownMinutesChanged(string? value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
        {
            _settings.Update(s => s with { Calendar = s.Calendar with { CountdownMinutes = minutes } });
        }
    }

    partial void OnRefreshMinutesChanged(string? value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
        {
            _settings.Update(s => s with { Calendar = s.Calendar with { RefreshMinutes = minutes } });
        }
    }

    [RelayCommand]
    private async Task AddFeedAsync()
    {
        if (string.IsNullOrWhiteSpace(FeedAddress))
        {
            FeedStatus = "Paste the calendar's secret iCal address first.";
            return;
        }

        FeedStatus = "Checking the address…";
        var problem = await _calendar.AddFeedAsync(FeedName, FeedAddress).ConfigureAwait(true);
        if (problem is null)
        {
            FeedStatus = $"Added {(string.IsNullOrWhiteSpace(FeedName) ? "the calendar" : FeedName.Trim())}. Its events appear in the island now and refresh every 15 minutes.";
            FeedName = string.Empty;
            FeedAddress = string.Empty;
        }
        else
        {
            FeedStatus = problem;
        }

        Refresh();
    }

    [RelayCommand]
    private async Task RefreshFeedsAsync()
    {
        FeedStatus = "Checking your calendars…";
        await _calendar.RefreshNowAsync().ConfigureAwait(true);
        FeedStatus = $"Checked at {DateTime.Now:t}. A brand-new event can take a few minutes to reach Google's iCal address.";
        Refresh();
    }

    [RelayCommand]
    private void RemoveFeed(string? id)
    {
        if (id is not null)
        {
            _calendar.RemoveFeed(id);
            FeedStatus = "Removed. Its address was deleted from Credential Manager too.";
            Refresh();
        }
    }

    [RelayCommand]
    private void AddEvent()
    {
        var title = EventTitle.Trim();
        if (title.Length == 0)
        {
            EventStatus = "Give the meeting a name.";
            return;
        }

        if (EventDate is not { } date)
        {
            EventStatus = "Pick a date.";
            return;
        }

        if (!TryTime(EventTime, out var time))
        {
            EventStatus = "Type the start time like 10:30 or 3:45 pm.";
            return;
        }

        var link = EventLink.Trim();
        if (link.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !(Uri.TryCreate(link, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps))
        {
            EventStatus = "Meeting links need to start with https://.";
            return;
        }

        var local = DateOnly.FromDateTime(date).ToDateTime(time, DateTimeKind.Unspecified);
        var start = new DateTimeOffset(local, CalendarService.Zone.GetUtcOffset(local));
        var minutes = int.TryParse(EventMinutes, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : 30;
        _calendar.AddLocal(new LocalEvent(Guid.NewGuid().ToString("N")[..12], title, start, start.AddMinutes(minutes), false, link.Length == 0 ? null : link));
        var join = JoinLinks.Find(link);
        EventStatus = $"Added {title} on {start:ddd d MMM} at {start:t}."
            + (join is not null ? $" The island shows Join ({join.Service})." : link.Length > 0 ? " The link isn't Meet, Teams or Zoom, so it's kept as the place." : string.Empty);
        EventTitle = string.Empty;
        EventLink = string.Empty;
        EventTime = string.Empty;
    }

    [RelayCommand]
    private void RemoveEvent(string? id)
    {
        if (id is not null)
        {
            _calendar.RemoveLocal(id);
            EventStatus = "Removed.";
        }
    }

    private static bool TryTime(string text, out TimeOnly time) =>
        Islet.Core.Notifications.NotificationPolicy.TryParseTime(text, out time)
        || TimeOnly.TryParse(text.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out time)
        || TimeOnly.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    private void OnCalendarChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        Feeds.Clear();
        foreach (var feed in _calendar.Feeds)
        {
            var status = _calendar.Status(feed.Id) switch
            {
                { Problem: { } problem } => problem,
                { FetchedAt: { } at } => $"Up to date · checked {at.ToLocalTime():t}",
                _ => "Not checked yet",
            };
            Feeds.Add(new FeedRow(feed.Id, feed.Name, status));
        }

        _ = LoadLocalAsync();
    }

    private async Task LoadLocalAsync()
    {
        IReadOnlyList<AgendaItem> items;
        try
        {
            var now = DateTimeOffset.Now;
            items = await _calendar.RangeAsync(now.AddHours(-1), now.AddDays(60)).ConfigureAwait(true);
        }
        catch (SqliteException)
        {
            return;
        }

        LocalEvents.Clear();
        foreach (var item in items.Where(i => i.FeedId is null))
        {
            // Date and time formatted apart: inside a custom format, "t" is the AM/PM letter.
            var when = $"{item.Start.ToLocalTime():ddd d MMM}, {item.Start.ToLocalTime():t}–{item.End.ToLocalTime():t}" + (item.Join is { } join ? $" · {join.Service}" : item.Location is { } place ? $" · {place}" : string.Empty);
            LocalEvents.Add(new LocalEventRow(item.Uid, item.Title, when));
        }
    }
}
