using Islet.Core.Agents;

namespace Islet.Core.Tests.Agents;

/// <summary>Fixtures follow the documented hook inputs (code.claude.com/docs/en/hooks).</summary>
public class AgentSessionTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
    private readonly AgentSessionTracker _tracker = new();
    private int _tick;

    private AgentSession? Send(string json) =>
        _tracker.Apply(AgentEvent.Parse("claude", json, [], T0.AddMilliseconds(++_tick * 10)));

    private static string Hook(string name, string extra = "") =>
        $$"""{"session_id":"s1","transcript_path":"t.jsonl","cwd":"D:\\work\\agent-playground","permission_mode":"default","hook_event_name":"{{name}}"{{(extra.Length > 0 ? "," + extra : "")}}}""";

    [Fact]
    public void A_session_starts_ready_and_works_after_a_prompt()
    {
        Send(Hook("SessionStart", "\"source\":\"startup\"")).ShouldNotBeNull().State.ShouldBe(AgentState.Idle);

        var s = Send(Hook("UserPromptSubmit", "\"prompt\":\"secret plans\"")).ShouldNotBeNull();

        s.State.ShouldBe(AgentState.Working);
        s.Action.ShouldBe("Thinking");
        s.Project.ShouldBe("agent-playground");
    }

    [Theory]
    [InlineData("Read", "\"file_path\":\"D:\\\\work\\\\App.xaml.cs\"", "Reading App.xaml.cs")]
    [InlineData("Edit", "\"file_path\":\"D:\\\\work\\\\App.xaml.cs\",\"old_string\":\"a\",\"new_string\":\"b\"", "Editing App.xaml.cs")]
    [InlineData("Write", "\"file_path\":\"/tmp/notes.md\",\"content\":\"x\"", "Writing notes.md")]
    [InlineData("Bash", "\"command\":\"npm test\"", "Running npm test")]
    [InlineData("Grep", "\"pattern\":\"TODO\"", "Searching for TODO")]
    [InlineData("WebFetch", "\"url\":\"https://docs.example.com/a\"", "Reading docs.example.com")]
    [InlineData("SomeMcpTool", "\"x\":1", "Using SomeMcpTool")]
    public void Tool_use_shows_a_verb(string tool, string input, string verb)
    {
        var s = Send(Hook("PreToolUse", $$"""
            "tool_name":"{{tool}}","tool_input":{{{input}}},"tool_use_id":"t1"
            """)).ShouldNotBeNull();

        s.Action.ShouldBe(verb);
        s.State.ShouldBe(AgentState.Working);
    }

    [Fact]
    public void Long_commands_are_truncated_and_prompts_are_never_kept()
    {
        var long_ = new string('x', 2000);
        var e = AgentEvent.Parse("claude", Hook("PreToolUse", $$"""
            "tool_name":"Bash","tool_input":{"command":"{{long_}}"},"tool_use_id":"t1"
            """), [], T0);

        e.Command!.Length.ShouldBe(AgentEvent.CommandLimit);
        AgentEvent.Parse("claude", Hook("UserPromptSubmit", "\"prompt\":\"secret plans\""), [], T0).Message.ShouldBeNull();
    }

    [Fact]
    public void Tool_done_returns_to_thinking()
    {
        Send(Hook("PreToolUse", "\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"ls\"},\"tool_use_id\":\"t1\""));

        var s = Send(Hook("PostToolUse", "\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"ls\"},\"tool_response\":{},\"tool_use_id\":\"t1\"")).ShouldNotBeNull();

        s.Action.ShouldBe("Thinking");
    }

    [Fact]
    public void A_late_pre_tool_use_after_its_post_is_ignored()
    {
        Send(Hook("UserPromptSubmit", "\"prompt\":\"go\""));
        Send(Hook("PostToolUse", "\"tool_name\":\"Read\",\"tool_input\":{\"file_path\":\"a.cs\"},\"tool_response\":{},\"tool_use_id\":\"t9\""));

        var s = Send(Hook("PreToolUse", "\"tool_name\":\"Read\",\"tool_input\":{\"file_path\":\"a.cs\"},\"tool_use_id\":\"t9\"")).ShouldNotBeNull();

        s.Action.ShouldBe("Thinking");
    }

    [Fact]
    public void An_older_post_does_not_clear_a_newer_action()
    {
        Send(Hook("PreToolUse", "\"tool_name\":\"Read\",\"tool_input\":{\"file_path\":\"a.cs\"},\"tool_use_id\":\"t1\""));
        Send(Hook("PreToolUse", "\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"npm test\"},\"tool_use_id\":\"t2\""));

        var s = Send(Hook("PostToolUse", "\"tool_name\":\"Read\",\"tool_input\":{\"file_path\":\"a.cs\"},\"tool_response\":{},\"tool_use_id\":\"t1\"")).ShouldNotBeNull();

        s.Action.ShouldBe("Running npm test");
    }

    [Fact]
    public void Tool_failure_is_remembered_but_an_interrupt_is_not_an_error()
    {
        Send(Hook("PreToolUse", "\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"make\"},\"tool_use_id\":\"t1\""));
        Send(Hook("PostToolUseFailure", "\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"make\"},\"tool_use_id\":\"t1\",\"error\":\"Exit code 2\"")).ShouldNotBeNull().LastError.ShouldBe("Bash failed");

        var fresh = new AgentSessionTracker();
        fresh.Apply(AgentEvent.Parse("claude", Hook("PostToolUseFailure", "\"tool_name\":\"Bash\",\"tool_use_id\":\"t2\",\"error\":\"aborted\",\"is_interrupt\":true"), [], T0))!.LastError.ShouldBeNull();
    }

    [Fact]
    public void Permission_and_notifications_need_input()
    {
        Send(Hook("PermissionRequest", "\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"rm -rf node_modules\"}")).ShouldNotBeNull().State.ShouldBe(AgentState.NeedsInput);
        Send(Hook("Notification", "\"message\":\"Claude is waiting for your input\",\"notification_type\":\"idle_prompt\"")).ShouldNotBeNull().Action.ShouldBe("Waiting for you");
    }

    [Fact]
    public void Stop_is_done_with_a_preview_of_the_last_message()
    {
        var reply = "I've completed the refactoring. " + new string('y', 300);

        var s = Send(Hook("Stop", $"\"stop_hook_active\":false,\"last_assistant_message\":\"{reply}\"")).ShouldNotBeNull();

        s.State.ShouldBe(AgentState.Done);
        s.LastMessage!.Length.ShouldBe(AgentEvent.MessageLimit);
        s.LastMessage.ShouldStartWith("I've completed the refactoring.");
    }

    [Fact]
    public void Stop_failure_keeps_the_error_type()
    {
        var s = Send(Hook("StopFailure", "\"error\":\"rate_limit\",\"error_details\":\"429 Too Many Requests\",\"last_assistant_message\":\"API Error: Rate limit reached\"")).ShouldNotBeNull();

        s.State.ShouldBe(AgentState.Error);
        s.LastError.ShouldBe("rate_limit");
        s.Detail.ShouldBe("API Error: Rate limit reached");
    }

    [Fact]
    public void Session_end_removes_it()
    {
        string? ended = null;
        _tracker.Ended += (_, id) => ended = id;
        Send(Hook("SessionStart", "\"source\":\"startup\""));

        Send(Hook("SessionEnd", "\"reason\":\"prompt_input_exit\"")).ShouldBeNull();

        _tracker.Sessions.ShouldBeEmpty();
        ended.ShouldBe("s1");
    }

    [Fact]
    public void Ask_and_plan_tools_have_their_own_verbs_and_the_plan_text()
    {
        var e = AgentEvent.Parse("claude", Hook("PreToolUse", "\"tool_name\":\"ExitPlanMode\",\"tool_input\":{\"plan\":\"# Plan\\n1. Do it\",\"planFilePath\":\"p.md\"},\"tool_use_id\":\"t1\""), [], T0);

        AgentVerbs.For(e).ShouldBe("Proposing a plan");
        e.Plan.ShouldBe("# Plan\n1. Do it");
    }
}
