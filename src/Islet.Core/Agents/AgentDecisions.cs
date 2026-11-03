using System.Text.Json;
using System.Text.Json.Nodes;

namespace Islet.Core.Agents;

/// <summary>Which card a decision event needs, or none.</summary>
public enum DecisionKind
{
    None,
    Permission,
    Question,
    Plan,
}

/// <summary>One AskUserQuestion question as the island shows it.</summary>
public sealed record AgentQuestion(string Text, string Header, bool MultiSelect, IReadOnlyList<(string Label, string? Description)> Options);

/// <summary>
/// AGT-12/13/14: what each decision looks like on stdout, in the shapes documented at
/// code.claude.com/docs/en/hooks. "No decision" is always null (empty stdout).
/// Never auto-approves: every allow comes from an explicit owner choice.
/// </summary>
public static class AgentDecisions
{
    public static DecisionKind KindOf(AgentEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return (e.Name, e.ToolName) switch
        {
            // Answered (or sent back to the terminal) at PreToolUse; the duplicate PermissionRequest is skipped.
            ("PermissionRequest", "AskUserQuestion" or "ExitPlanMode") => DecisionKind.None,
            ("PermissionRequest", _) => DecisionKind.Permission,
            ("PreToolUse", "AskUserQuestion") => DecisionKind.Question,
            ("PreToolUse", "ExitPlanMode") => DecisionKind.Plan,
            _ => DecisionKind.None,
        };
    }

    public static string AllowPermission() => Output("PermissionRequest", new JsonObject
    {
        ["decision"] = new JsonObject { ["behavior"] = "allow" },
    });

    public static string DenyPermission(string? note) => Output("PermissionRequest", new JsonObject
    {
        ["decision"] = new JsonObject
        {
            ["behavior"] = "deny",
            ["message"] = string.IsNullOrWhiteSpace(note) ? "Denied from Islet." : note.Trim(),
        },
    });

    /// <summary>AskUserQuestion: allow + updatedInput echoing the questions and adding {question text: label}.</summary>
    public static string AnswerQuestions(string hookPayload, IReadOnlyDictionary<string, string> answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var input = ToolInput(hookPayload);
        var map = new JsonObject();
        foreach (var (question, label) in answers)
        {
            map[question] = label;
        }

        input["answers"] = map;
        return Output("PreToolUse", new JsonObject
        {
            ["permissionDecision"] = "allow",
            ["updatedInput"] = input,
        });
    }

    public static string ApprovePlan() => Output("PreToolUse", new JsonObject { ["permissionDecision"] = "allow" });

    /// <summary>Keep planning: deny ExitPlanMode with the owner's note as feedback to Claude.</summary>
    public static string KeepPlanning(string? note) => Output("PreToolUse", new JsonObject
    {
        ["permissionDecision"] = "deny",
        ["permissionDecisionReason"] = string.IsNullOrWhiteSpace(note) ? "Keep planning; the plan isn't approved yet." : note.Trim(),
    });

    /// <summary>"Answer in terminal" for questions and plans: Claude Code shows its normal prompt.</summary>
    public static string AskInTerminal() => Output("PreToolUse", new JsonObject { ["permissionDecision"] = "ask" });

    /// <summary>For history: what the owner chose, from the output Islet sent (null = no decision).</summary>
    public static string OutcomeOf(string? output)
    {
        if (output is null)
        {
            return "terminal";
        }

        var specific = JsonNode.Parse(output)?["hookSpecificOutput"];
        var choice = specific?["decision"]?["behavior"]?.GetValue<string>() ?? specific?["permissionDecision"]?.GetValue<string>();
        return choice switch
        {
            "allow" => "approved",
            "deny" => "denied",
            "ask" => "terminal",
            _ => "unknown",
        };
    }

    public static IReadOnlyList<AgentQuestion> Questions(string hookPayload)
    {
        var input = ToolInput(hookPayload);
        if (input["questions"] is not JsonArray questions)
        {
            return [];
        }

        var result = new List<AgentQuestion>();
        foreach (var q in questions.OfType<JsonObject>())
        {
            var options = (q["options"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(o => (Label: o["label"]?.GetValue<string>() ?? string.Empty, Description: o["description"]?.GetValue<string>()))
                .Where(o => o.Label.Length > 0)
                .ToList();
            result.Add(new AgentQuestion(
                q["question"]?.GetValue<string>() ?? string.Empty,
                q["header"]?.GetValue<string>() ?? string.Empty,
                q["multiSelect"]?.GetValue<bool>() ?? false,
                options));
        }

        return result;
    }

    private static JsonObject ToolInput(string hookPayload) =>
        JsonNode.Parse(hookPayload)?["tool_input"]?.DeepClone() as JsonObject ?? [];

    private static string Output(string eventName, JsonObject specific)
    {
        specific.Insert(0, "hookEventName", eventName);
        return new JsonObject { ["hookSpecificOutput"] = specific }.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }
}
