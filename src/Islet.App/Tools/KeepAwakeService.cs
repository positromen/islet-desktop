using System.Globalization;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.Core.Activities;
using Islet.Platform.Power;
using Microsoft.Extensions.Logging;

namespace Islet.App.Tools;

/// <summary>
/// TLS-19: keep the PC awake until turned off or for a while (30 min, 1 h, 2 h), optionally with the
/// screen on; an Ambient item in the pill says so. Ctrl+Alt+K toggles it. Calls run on the UI thread.
/// </summary>
public sealed class KeepAwakeService(IActivityEngine activities, TimeProvider time, ILogger<KeepAwakeService> logger) : IDisposable
{
    public const string ActivityId = "tools.awake";

    private DispatcherTimer? _timer;
    private DateTimeOffset? _until;

    public bool On { get; private set; }

    public bool Display { get; private set; }

    /// <summary>Raised after it turns on or off.</summary>
    public event EventHandler? Changed;

    public void Toggle()
    {
        if (On)
        {
            Stop();
        }
        else
        {
            Start(null);
        }
    }

    public void Start(TimeSpan? duration, bool display = false)
    {
        if (!KeepAwake.On(display))
        {
            logger.LogWarning("Keep-awake request refused by Windows");
            return;
        }

        On = true;
        Display = display;
        _until = duration is { } d ? time.GetUtcNow() + d : null;
        _timer ??= UiTimers.Create(TimeSpan.FromSeconds(30), (_, _) => Tick(), System.Windows.Application.Current.Dispatcher);
        UiTimers.Start(_timer);
        logger.LogInformation("Keep-awake on{For}{Display}", duration is { } t ? string.Create(CultureInfo.InvariantCulture, $" for {t.TotalMinutes:0} min") : " until turned off", display ? " (screen on)" : string.Empty);
        Announce();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Stop()
    {
        KeepAwake.Off();
        if (_timer is not null)
        {
            UiTimers.Stop(_timer);
        }

        On = false;
        _until = null;
        activities.Dismiss(ActivityId);
        logger.LogInformation("Keep-awake off");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (On)
        {
            KeepAwake.Off();
        }
    }

    private void Tick()
    {
        if (_until is { } end && time.GetUtcNow() >= end)
        {
            Stop();
            return;
        }

        Announce();
    }

    // Ambient: beside the pill, under timers and countdowns, never taking it from a real activity.
    private void Announce()
    {
        var left = _until is { } end ? end - time.GetUtcNow() : (TimeSpan?)null;
        var text = left is { } l ? $"Awake · {(l.TotalHours >= 1 ? $"{(int)l.TotalHours}h {l.Minutes}m" : $"{Math.Max(1, (int)Math.Ceiling(l.TotalMinutes))}m")}" : "Awake";
        activities.Post(new ActivityRequest(ActivityId, "tools", ActivityPriority.Ambient, text, null, "", Duration: null, CoalesceKey: ActivityId, AmbientRank: AmbientRanks.Countdown - 5));
    }
}
