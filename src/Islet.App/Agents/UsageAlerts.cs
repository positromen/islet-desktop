using System.Globalization;
using System.IO;
using Islet.Core;
using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Agents.Usage;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// AGT-24: island alerts when the Claude account's 5-hour or weekly limit, or the owner's own
/// daily or weekly budget, crosses 70% and 90% (once each per window; marks survive restarts).
/// 90% is High priority, 70% Normal. Runs on the UI thread.
/// </summary>
public sealed class UsageAlerts(ClaudeUsageService account, UsageTracker tokens, ISettingsService settings, IActivityEngine activities, IsletPaths paths, TimeProvider time, ILogger<UsageAlerts> logger)
{
    private UsageWarnings? _warnings;

    private string StateFile => Path.Combine(paths.Root, "usage-warnings.json");

    public void Start()
    {
        _warnings = new UsageWarnings(marks: UsageWarnings.Load(File.Exists(StateFile) ? File.ReadAllText(StateFile) : null));
        account.Changed += (_, _) => Later();
        tokens.Changed += (_, _) => Later();
        Later();
    }

    /// <summary>Runs the check now (also the dev action); returns what was announced.</summary>
    public IReadOnlyList<UsageAlert> Check()
    {
        if (_warnings is null)
        {
            return [];
        }

        var agents = settings.Current.Agents;
        var meters = new List<UsageMeter>();
        if (agents.LimitWarnings && account.Current is { } usage)
        {
            meters.AddRange(UsageWarnings.AccountMeters(usage.FiveHour, usage.SevenDay));
        }

        if (tokens.Summary is { } summary)
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.Local).Date);
            meters.AddRange(UsageWarnings.BudgetMeters(summary, agents.DailyBudgetUsd, agents.WeeklyBudgetUsd, today));
        }

        var alerts = _warnings.Check(meters);
        foreach (var alert in alerts)
        {
            Announce(alert);
        }

        try
        {
            File.WriteAllText(StateFile, _warnings.Save());
        }
        catch (IOException)
        {
            // Next check saves again.
        }

        return alerts;
    }

    // Both sources raise on worker threads; the check and the island post run on the UI thread.
    private void Later() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Check());

    private void Announce(UsageAlert alert)
    {
        var now = time.GetUtcNow();
        var detail = alert.Resets is { } resets
            ? ClaudeUsage.Describe(new UsageWindow(alert.Percent, resets), now)
            : string.Create(CultureInfo.CurrentCulture, $"{alert.Percent:0}% of your API-equivalent budget");
        logger.LogInformation("Usage warning: {Label} at {Threshold}%", alert.Label, alert.Threshold);
        activities.Post(new ActivityRequest(
            $"agents.usage.{alert.MeterId}",
            "agents",
            alert.Threshold >= 90 ? ActivityPriority.High : ActivityPriority.Normal,
            $"{alert.Label}: {alert.Threshold}% used",
            detail,
            "",
            GlowColor: alert.Threshold >= 90 ? "#FF4D4F" : "#FFB020",
            Duration: TimeSpan.FromSeconds(8),
            CoalesceKey: $"agents.usage.{alert.MeterId}"));
    }
}
