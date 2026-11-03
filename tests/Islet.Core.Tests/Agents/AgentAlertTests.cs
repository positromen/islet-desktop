using Islet.Core.Agents;
using Islet.Core.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Agents;

public class AgentAlertTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly AgentSettings _settings = new();

    private AgentAlertPolicy Policy() => new(_time);

    private static AgentEvent E(string json) => AgentEvent.Parse("claude", json, [], DateTimeOffset.UnixEpoch);

    [Fact]
    public void Stop_previews_the_last_reply_in_green_with_a_sound()
    {
        var reply = new string('x', 300);
        var alert = Policy().For(E($$"""{"session_id":"s","hook_event_name":"Stop","last_assistant_message":"{{reply}}"}"""), null, _settings)!;

        alert.Kind.ShouldBe(AgentAlertKind.Done);
        alert.GlowColor.ShouldBe(AgentAlertPolicy.Green);
        alert.Subtitle!.Length.ShouldBeLessThanOrEqualTo(140);
        alert.PlaySound.ShouldBeTrue();
    }

    [Theory]
    [InlineData("rate_limit", "Rate limit reached")]
    [InlineData("authentication_failed", "Sign-in needed")]
    [InlineData("server_error", "Server error")]
    [InlineData("something_new", "Stopped with an error")]
    public void Stop_failure_names_the_error_type(string error, string title)
    {
        var alert = Policy().For(E($$"""{"session_id":"s","hook_event_name":"StopFailure","error":"{{error}}"}"""), null, _settings)!;

        alert.Kind.ShouldBe(AgentAlertKind.Error);
        alert.GlowColor.ShouldBe(AgentAlertPolicy.Red);
        alert.Title!.ShouldStartWith(title);
    }

    [Fact]
    public void Rate_limit_and_tool_errors_are_distinct()
    {
        var rate = Policy().For(E("""{"session_id":"s","hook_event_name":"StopFailure","error":"rate_limit"}"""), null, _settings)!;
        var tool = Policy().For(E("""{"session_id":"s","hook_event_name":"PostToolUseFailure","tool_name":"Bash","error":"exit 1","is_interrupt":false}"""), null, _settings)!;

        tool.Title.ShouldNotBe(rate.Title);
        tool.Title!.ShouldStartWith("Bash failed");
        tool.PlaySound.ShouldBeFalse();
    }

    [Fact]
    public void Interrupted_tool_is_not_an_error() =>
        Policy().For(E("""{"session_id":"s","hook_event_name":"PostToolUseFailure","tool_name":"Bash","is_interrupt":true}"""), null, _settings).ShouldBeNull();

    [Fact]
    public void Needs_input_sounds_once_per_burst_without_a_banner()
    {
        var policy = Policy();
        var permission = policy.For(E("""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"Bash"}"""), null, _settings)!;
        var notification = policy.For(E("""{"session_id":"s","hook_event_name":"Notification","notification_type":"permission_prompt"}"""), null, _settings)!;

        permission.Title.ShouldBeNull();
        permission.GlowColor.ShouldBe(AgentAlertPolicy.Amber);
        permission.PlaySound.ShouldBeTrue();
        notification.PlaySound.ShouldBeFalse();

        _time.Advance(AgentAlertPolicy.SoundDebounce);
        policy.For(E("""{"session_id":"s","hook_event_name":"PreToolUse","tool_name":"AskUserQuestion"}"""), null, _settings)!.PlaySound.ShouldBeTrue();
    }

    [Fact]
    public void Each_sound_can_be_muted()
    {
        var muted = new AgentSettings { SoundOnDone = false, SoundOnError = false, SoundOnNeedsInput = false };

        Policy().For(E("""{"session_id":"s","hook_event_name":"Stop"}"""), null, muted)!.PlaySound.ShouldBeFalse();
        Policy().For(E("""{"session_id":"s","hook_event_name":"StopFailure","error":"rate_limit"}"""), null, muted)!.PlaySound.ShouldBeFalse();
        Policy().For(E("""{"session_id":"s","hook_event_name":"PermissionRequest"}"""), null, muted)!.PlaySound.ShouldBeFalse();
    }

    [Fact]
    public void Routine_events_do_not_alert()
    {
        Policy().For(E("""{"session_id":"s","hook_event_name":"PreToolUse","tool_name":"Read"}"""), null, _settings).ShouldBeNull();
        Policy().For(E("""{"session_id":"s","hook_event_name":"PostToolUse","tool_name":"Read"}"""), null, _settings).ShouldBeNull();
    }
}
