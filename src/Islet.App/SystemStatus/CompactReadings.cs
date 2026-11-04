using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Settings;
using Islet.Core.SystemStatus;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-16: up to two readings beside the collapsed pill ("CPU 12% · RAM 48%"), as an Ambient item
/// so any real activity takes the island first. Sampled at the compact rate (3–10 s) only while a
/// metric is chosen; nothing chosen means nothing sampled and no item.
/// </summary>
public sealed class CompactReadings(SystemSampler sampler, IActivityEngine activities, ISettingsService settings) : IDisposable
{
    public const string ActivityId = "status.compact";
    private const string Owner = "compact-readings";

    private string? _shown;

    public void Start()
    {
        settings.Changed += OnSettingsChanged;
        sampler.Sampled += OnSampled;
        Apply(settings.Current.Status.Normalized());
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        sampler.Sampled -= OnSampled;
        sampler.Demand(Owner, null);
    }

    private static IReadOnlyList<string> Chosen(StatusSettings status) =>
        [.. new[] { status.CompactFirst, status.CompactSecond }.OfType<string>()];

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Status != e.Previous.Status)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => Apply(e.Current.Status.Normalized()));
        }
    }

    private void Apply(StatusSettings status)
    {
        if (Chosen(status).Count == 0)
        {
            sampler.Demand(Owner, null);
            activities.Dismiss(ActivityId);
            _shown = null;
            return;
        }

        sampler.Demand(Owner, SampleDemand.Compact(status.RefreshSeconds));
        if (sampler.Latest is { } latest)
        {
            OnSampled(this, latest);
        }
    }

    private void OnSampled(object? sender, SystemSample sample)
    {
        var chosen = Chosen(settings.Current.Status.Normalized());
        if (chosen.Count == 0)
        {
            return;
        }

        var text = string.Join(" · ", chosen.Select(m => Metrics.Compact(m, sample)).OfType<string>());
        if (text.Length == 0 || text == _shown)
        {
            return;
        }

        _shown = text;
        activities.Post(new ActivityRequest(ActivityId, "status", ActivityPriority.Ambient, text, null, "", null, Duration: null, CoalesceKey: ActivityId));
    }
}
