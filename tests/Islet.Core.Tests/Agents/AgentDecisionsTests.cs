using System.Text.Json.Nodes;
using Islet.Core.Agents;

namespace Islet.Core.Tests.Agents;

public class AgentDecisionsTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    private const string AskPayload = """
        {"session_id":"s1","hook_event_name":"PreToolUse","tool_name":"AskUserQuestion","tool_use_id":"t1",
         "tool_input":{"questions":[{"question":"Which framework?","header":"Framework","multiSelect":false,
           "options":[{"label":"React","description":"Component library"},{"label":"Vue","description":"Progressive framework"}]}]}}
        """;

    private static AgentEvent E(string json) => AgentEvent.Parse("claude", json, [], T0);

    [Theory]
    [InlineData("""{"hook_event_name":"PermissionRequest","tool_name":"Bash","tool_input":{"command":"ls"}}""", DecisionKind.Permission)]
    [InlineData("""{"hook_event_name":"PermissionRequest","tool_name":"AskUserQuestion","tool_input":{}}""", DecisionKind.None)]
    [InlineData("""{"hook_event_name":"PermissionRequest","tool_name":"ExitPlanMode","tool_input":{}}""", DecisionKind.None)]
    [InlineData("""{"hook_event_name":"PreToolUse","tool_name":"AskUserQuestion","tool_input":{}}""", DecisionKind.Question)]
    [InlineData("""{"hook_event_name":"PreToolUse","tool_name":"ExitPlanMode","tool_input":{"plan":"x"}}""", DecisionKind.Plan)]
    [InlineData("""{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"ls"}}""", DecisionKind.None)]
    public void Decision_kind_per_event(string json, DecisionKind kind) => AgentDecisions.KindOf(E(json)).ShouldBe(kind);

    [Fact]
    public void Allow_matches_the_documented_shape() =>
        AgentDecisions.AllowPermission().ShouldBe("""{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}""");

    [Fact]
    public void Deny_carries_the_owner_note_as_message()
    {
        var json = JsonNode.Parse(AgentDecisions.DenyPermission("  Use the staging DB instead  "))!;

        json["hookSpecificOutput"]!["decision"]!["behavior"]!.GetValue<string>().ShouldBe("deny");
        json["hookSpecificOutput"]!["decision"]!["message"]!.GetValue<string>().ShouldBe("Use the staging DB instead");
    }

    [Fact]
    public void Answer_echoes_the_questions_and_adds_answers()
    {
        var json = JsonNode.Parse(AgentDecisions.AnswerQuestions(AskPayload, new Dictionary<string, string> { ["Which framework?"] = "React" }))!;
        var specific = json["hookSpecificOutput"]!;

        specific["hookEventName"]!.GetValue<string>().ShouldBe("PreToolUse");
        specific["permissionDecision"]!.GetValue<string>().ShouldBe("allow");
        specific["updatedInput"]!["questions"]!.AsArray().Count.ShouldBe(1);
        specific["updatedInput"]!["answers"]!["Which framework?"]!.GetValue<string>().ShouldBe("React");
    }

    [Fact]
    public void Questions_are_read_for_the_card()
    {
        var q = AgentDecisions.Questions(AskPayload).ShouldHaveSingleItem();

        q.Text.ShouldBe("Which framework?");
        q.Header.ShouldBe("Framework");
        q.MultiSelect.ShouldBeFalse();
        q.Options.Select(o => o.Label).ShouldBe(["React", "Vue"]);
    }

    [Fact]
    public void Plan_approve_keep_planning_and_terminal()
    {
        JsonNode.Parse(AgentDecisions.ApprovePlan())!["hookSpecificOutput"]!["permissionDecision"]!.GetValue<string>().ShouldBe("allow");

        var keep = JsonNode.Parse(AgentDecisions.KeepPlanning("Split step 3"))!["hookSpecificOutput"]!;
        keep["permissionDecision"]!.GetValue<string>().ShouldBe("deny");
        keep["permissionDecisionReason"]!.GetValue<string>().ShouldBe("Split step 3");

        AgentDecisions.AskInTerminal().ShouldBe("""{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"ask"}}""");
    }
}
