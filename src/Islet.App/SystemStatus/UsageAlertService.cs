using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Settings;
using Islet.Core.SystemStatus;
using Microsoft.Extensions.Logging;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-17: high-use alerts. While the switch is on it asks the shared sampler for a reading every
/// 5 s and posts one island activity per episode (UsageAlerts decides). Off, it samples nothing.
/// </summary>
public sealed class UsageAlertService(SystemSampler sampler, IActivityEngine activities, ISettingsService settings, ILogger<UsageAlertService> logger) : IDisposable
{
    public const string ActivityPrefix = "status.alert.";
    private const string Owner = "usage-alerts";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    private readonly UsageAlerts _alerts = new();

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

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Status.Alerts != e.Previous.Status.Alerts)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => Apply(e.Current.Status.Normalized()));
        }
    }

    private void Apply(StatusSettings status) => sampler.Demand(Owner, status.Alerts ? Every : null);

    private void OnSampled(object? sender, SystemSample sample)
    {
        if (!settings.Current.Status.Alerts)
        {
            return;
        }

        foreach (var alert in _alerts.Feed(sample))
        {
            logger.LogInformation("High use: {Metric} at {Value:0}% for 30 s", alert.Metric, alert.Value);
            activities.Post(new ActivityRequest(
                ActivityPrefix + alert.Metric,
                "status",
                ActivityPriority.Normal,
                alert.Title,
                "for the last 30 seconds",
                alert.Metric == Metrics.Ram ? "\uE964" : "\uE950",
                "#FFB020",
                TimeSpan.FromSeconds(6),
                CoalesceKey: ActivityPrefix + alert.Metric));
        }
    }
}
