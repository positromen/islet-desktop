using Islet.Core.Settings;

namespace Islet.Core.Agents;

public enum AgentAlertKind
{
    Done,
    NeedsInput,
    Error,
}

/// <summary>
/// One alert: a banner (null when the live activity already says it, e.g. needs-input) and
/// whether to play the sound for <see cref="Kind"/>.
/// </summary>
public sealed record AgentAlert(AgentAlertKind Kind, string? Title, string? Subtitle, bool PlaySound, Activities.ActivityBanner? Banner = null)
{
    public string GlowColor => Kind switch
    {
        AgentAlertKind.Done => AgentAlertPolicy.Green,
        AgentAlertKind.NeedsInput => AgentAlertPolicy.Amber,
        _ => AgentAlertPolicy.Red,
    };
}

/// <summary>
/// AGT-09/10/11: which agent events alert, and how. Completion previews Claude's last reply;
/// errors name the failure type; needs-input only sounds (the amber activity and the card
/// show it). A burst of needs-input events for one session sounds once.
/// </summary>
public sealed class AgentAlertPolicy(TimeProvider time)
{
    public const string Green = Activities.ActivityBanner.Green;
    public const string Amber = Activities.ActivityBanner.Amber;
    public const string Red = Activities.ActivityBanner.Red;

    public static readonly TimeSpan SoundDebounce = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, DateTimeOffset> _lastNeedsInputSound = new(StringComparer.Ordinal);

    public AgentAlert? For(AgentEvent e, AgentSession? session, AgentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(settings);
        var project = session?.Project ?? "Claude Code";
        switch (e.Name)
        {
            case "Stop":
                return new AgentAlert(AgentAlertKind.Done, $"Done · {project}", Activities.ActivityText.OneLine(e.Message) ?? "Claude finished.", settings.SoundOnDone,
                    new(Activities.BannerKind.AgentDone, project, "Done", session is null ? null : Activities.ActivityBanner.Duration(e.At - session.StartedAt)));
            case "StopFailure":
                return new AgentAlert(AgentAlertKind.Error, $"{ErrorTitle(e.Error)} · {project}", ErrorHint(e.Error), settings.SoundOnError,
                    new(Activities.BannerKind.AgentFailed, project, ErrorTitle(e.Error), "Open"));
            case "PostToolUseFailure" when !e.IsInterrupt:
                // Failing commands are routine while an agent works: a banner, no sound.
                return new AgentAlert(AgentAlertKind.Error, $"{e.ToolName ?? "A tool"} failed · {project}", Activities.ActivityText.OneLine(e.Error), PlaySound: false,
                    Banner: new(Activities.BannerKind.AgentFailed, project, $"{e.ToolName ?? "A tool"} failed", "Open"));
            case "PermissionRequest":
            case "PreToolUse" when e.ToolName is "AskUserQuestion" or "ExitPlanMode":
            case "Notification" when e.NotificationType is "permission_prompt" or "idle_prompt" or "agent_needs_input" or "elicitation_dialog":
                return new AgentAlert(AgentAlertKind.NeedsInput, null, null, settings.SoundOnNeedsInput && NeedsInputSoundDue(e.SessionId));
            default:
                return null;
        }
    }

    /// <summary>StopFailure <c>error</c> values from the hook docs; unknown ones get the generic title.</summary>
    public static string ErrorTitle(string? error) => error switch
    {
        "rate_limit" => "Rate limit reached",
        "overloaded" => "Claude is overloaded",
        "authentication_failed" => "Sign-in needed",
        "billing_error" => "Billing problem",
        "invalid_request" => "Request was rejected",
        "server_error" => "Server error",
        "max_output_tokens" => "Reply hit the length limit",
        _ => "Stopped with an error",
    };

    private static string ErrorHint(string? error) => error switch
    {
        "rate_limit" => "Wait a little, then continue in the terminal.",
        "overloaded" or "server_error" => "Try again in the terminal in a moment.",
        "authentication_failed" => "Sign in again in the terminal.",
        "billing_error" => "Check your plan or billing, then continue.",
        "max_output_tokens" => "Ask Claude to continue in the terminal.",
        _ => "See the terminal for details.",
    };

    private bool NeedsInputSoundDue(string sessionId)
    {
        var now = time.GetUtcNow();
        if (_lastNeedsInputSound.TryGetValue(sessionId, out var last) && now - last < SoundDebounce)
        {
            return false;
        }

        _lastNeedsInputSound[sessionId] = now;
        return true;
    }
}
