using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Calendar;
using Islet.Core.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Islet.App.Calendar;

/// <summary>
/// CAL-01: the countdown beside the pill, from 30 minutes (the setting) before the next timed
/// event until two minutes after it starts. It is an Ambient item, so a real activity always
/// takes the pill first. It wakes only when the text changes: no per-second timer.
/// </summary>
public sealed class CalendarCountdown(CalendarService calendar, IActivityEngine activities, ISettingsService settings, TimeProvider time, ILogger<CalendarCountdown> logger) : IDisposable
{
    public const string ActivityId = "calendar.countdown";

    private ITimer? _timer;
    private string? _shown;

    public void Start()
    {
        _timer = time.CreateTimer(_ => Application.Current?.Dispatcher.BeginInvoke(() => _ = EvaluateAsync()), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        calendar.Changed += OnCalendarChanged;
        _ = EvaluateAsync();
    }

    public void Dispose()
    {
        calendar.Changed -= OnCalendarChanged;
        _timer?.Dispose();
    }

    private void OnCalendarChanged(object? sender, EventArgs e) => _ = EvaluateAsync();

    /// <summary>"Google Meet" for a call, the room for an in-person event; never a raw link.</summary>
    private static string? Where(AgendaItem e) =>
        e.Join?.Service ?? (e.Location is { } place && !Uri.TryCreate(place, UriKind.Absolute, out _) ? place : null);

    private async Task EvaluateAsync()
    {
        var now = time.GetUtcNow();
        var lead = TimeSpan.FromMinutes(settings.Current.Calendar.Normalized().CountdownMinutes);
        IReadOnlyList<AgendaItem> items;
        try
        {
            // Today and tomorrow cover every countdown and the next start after it.
            items = await calendar.RangeAsync(now - Countdown.NowFor, now + TimeSpan.FromDays(2)).ConfigureAwait(true);
        }
        catch (SqliteException ex)
        {
            logger.LogWarning(ex, "Calendar countdown couldn't read the agenda");
            return;
        }

        if (Countdown.For(items, now, lead) is { } countdown)
        {
            if (countdown.Text != _shown)
            {
                activities.Post(new ActivityRequest(
                    ActivityId,
                    "calendar",
                    ActivityPriority.Ambient,
                    countdown.Text,
                    Where(countdown.Event),
                    "",
                    Duration: null,
                    CoalesceKey: ActivityId,
                    AmbientRank: AmbientRanks.Countdown));
                if (_shown is null)
                {
                    logger.LogInformation("Calendar countdown started ({Minutes} min to go)", countdown.MinutesLeft);
                }

                _shown = countdown.Text;
            }
        }
        else if (_shown is not null)
        {
            activities.Dismiss(ActivityId);
            _shown = null;
        }

        // A little past the change, so the next evaluation lands on the new text.
        var next = Countdown.NextChange(items, now, lead) is { } at ? at - now + TimeSpan.FromMilliseconds(250) : TimeSpan.FromHours(1);
        _timer?.Change(next < TimeSpan.Zero ? TimeSpan.Zero : next, Timeout.InfiniteTimeSpan);
    }
}
