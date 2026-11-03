using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Activities;

public sealed class ActivityTextTests
{
    [Fact]
    public void Multi_line_output_becomes_its_first_line_with_a_hint_of_more()
    {
        ActivityText.OneLine("\n  cursor at 721,30; pet before: 1430\npet after find: 834\nException calling")
            .ShouldBe("cursor at 721,30; pet before: 1430 …");
    }

    [Fact]
    public void Long_lines_are_cut_and_whitespace_collapsed()
    {
        var text = ActivityText.OneLine("Exit   code 1\t" + new string('x', 200));
        text!.Length.ShouldBe(ActivityText.DefaultMax);
        text.ShouldStartWith("Exit code 1 x");
        text.ShouldEndWith("…");
        ActivityText.OneLine("All tests pass.").ShouldBe("All tests pass.");
        ActivityText.OneLine(null).ShouldBeNull();
    }

    [Fact]
    public void A_failed_tool_banner_shows_one_line_of_its_error()
    {
        var policy = new AgentAlertPolicy(new FakeTimeProvider());
        var e = AgentEvent.Parse("claude", """{"session_id":"s","hook_event_name":"PostToolUseFailure","tool_name":"Bash","error":"Exit code 1\ncursor at 721,30\nException calling","is_interrupt":false}""", [], DateTimeOffset.UnixEpoch);
        var alert = policy.For(e, null, new AgentSettings());
        alert.ShouldNotBeNull();
        alert.Subtitle.ShouldBe("Exit code 1 …");
        alert.Subtitle!.ShouldNotContain("\n");
    }
}
