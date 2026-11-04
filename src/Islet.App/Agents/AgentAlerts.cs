using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// AGT-09/10/11: turns agent events into island banners with a coloured glow and a sound per
/// event type (played by the notification gate, so the owner's rules apply). Banners stay a few
/// seconds; errors stay longer and rank higher.
/// </summary>
public sealed class AgentAlerts(AgentHub hub, AgentAlertPolicy policy, IActivityEngine activities, Notifications.NotificationGate sounds, ISettingsService settings, ILogger<AgentAlerts> logger) : IDisposable
{
    public const string ActivityPrefix = AgentHub.ActivityPrefix + "alert.";

    private static readonly TimeSpan DoneDuration = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan ErrorDuration = TimeSpan.FromSeconds(10);

    public void Start() => hub.EventApplied += OnEventApplied;

    public void Dispose() => hub.EventApplied -= OnEventApplied;

    private void OnEventApplied(object? sender, (AgentEvent Event, AgentSession? Session) applied)
    {
        var alert = policy.For(applied.Event, applied.Session, settings.Current.Agents);
        if (alert is null)
        {
            return;
        }

        if (alert.Title is not null)
        {
            var id = ActivityPrefix + applied.Event.SessionId;
            var error = alert.Kind == AgentAlertKind.Error;
            activities.Post(new ActivityRequest(
                id,
                "agent",
                error ? ActivityPriority.High : ActivityPriority.Normal,
                alert.Title,
                alert.Subtitle,
                error ? "" : "",
                alert.GlowColor,
                error ? ErrorDuration : DoneDuration,
                CoalesceKey: id,
                Sound: alert.PlaySound ? Sound(alert.Kind) : null,
                Banner: alert.Banner));
            logger.LogDebug("Agent alert {Kind} for {Session}", alert.Kind, applied.Event.SessionId);
        }

        else if (alert.PlaySound)
        {
            // Needs input has no banner (the decision card shows); its sound still follows the rules.
            sounds.PlaySound("agent", Sound(alert.Kind), ActivityPriority.Normal);
        }
    }

    private static string Sound(AgentAlertKind kind) => kind switch
    {
        AgentAlertKind.Done => "done",
        AgentAlertKind.NeedsInput => "attention",
        _ => "error",
    };
}
