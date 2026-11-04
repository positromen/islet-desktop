using System.Globalization;
using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Notifications;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.App.Notifications;

/// <summary>
/// ISL-16 / CUS-10: the idle line beside the pill (a greeting, the date or the owner's own words).
/// It's the lowest Ambient rank, so timers, the meeting countdown and live readings all win. It wakes
/// only when its text can change (a greeting boundary, or midnight), and does nothing while off.
/// </summary>
public sealed class IdleMessageService(IActivityEngine activities, ISettingsService settings, TimeProvider time, ILogger<IdleMessageService> logger) : IDisposable
{
    public const string ActivityId = "idle.message";

    private ITimer? _timer;
    private string? _shown;

    public void Start()
    {
        _timer = time.CreateTimer(_ => Application.Current?.Dispatcher.BeginInvoke(Apply), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        settings.Changed += OnSettingsChanged;
        Apply();
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        _timer?.Dispose();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (!Equals(e.Current.Notifications.IdleMessage, e.Previous.Notifications.IdleMessage))
        {
            Application.Current?.Dispatcher.BeginInvoke(Apply);
        }
    }

    private void Apply()
    {
        var idle = settings.Current.Notifications.Normalized().IdleMessage;
        var local = TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.Local).DateTime;
        var text = IdleMessage.For(idle, local, CultureInfo.CurrentCulture);
        if (text != _shown)
        {
            if (text is null)
            {
                activities.Dismiss(ActivityId);
            }
            else
            {
                activities.Post(new ActivityRequest(ActivityId, "idle", ActivityPriority.Ambient, text, null, idle.Mode == IdleMessageMode.Date ? "" : "", Duration: null, CoalesceKey: ActivityId, AmbientRank: AmbientRanks.Idle));
            }

            if ((_shown is null) != (text is null))
            {
                logger.LogInformation("Idle message {State}", text is null ? "off" : $"on ({idle.Mode})");
            }

            _shown = text;
        }

        var next = IdleMessage.NextChange(idle, local);
        _timer?.Change(next is { } at ? at - local + TimeSpan.FromSeconds(1) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }
}
