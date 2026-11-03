using System.Text.Json;
using Islet.Core.Ipc;

namespace Islet.Core.Agents;

/// <summary>
/// One hook event, parsed from the documented Claude Code input (code.claude.com/docs/en/hooks).
/// Prompts are never kept; commands are truncated (SPEC §3.6).
/// </summary>
public sealed record AgentEvent(
    string Agent,
    string SessionId,
    string Name,
    DateTimeOffset At,
    string? Cwd,
    string? ToolName,
    string? ToolUseId,
    string? Path,
    string? Command,
    string? Pattern,
    string? Message,
    string? NotificationType,
    string? Error,
    bool IsInterrupt,
    string? Plan,
    IReadOnlyList<AncestorProcess> Ancestry)
{
    public const int CommandLimit = 400;
    public const int MessageLimit = 140;

    public static AgentEvent Parse(string agent, string json, IReadOnlyList<AncestorProcess> ancestry, DateTimeOffset at)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var input = root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object ? ti : default;
        string? Input(string name) => input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        var name = Str(root, "hook_event_name") ?? "Unknown";
        var message = name switch
        {
            // Stop: Claude's last reply (preview only). StopFailure: the rendered API error.
            "Stop" or "StopFailure" => Str(root, "last_assistant_message"),
            _ => Str(root, "message"),
        };

        return new AgentEvent(
            agent,
            Str(root, "session_id") ?? "unknown",
            name,
            at,
            Str(root, "cwd"),
            Str(root, "tool_name"),
            Str(root, "tool_use_id"),
            Input("file_path") ?? Input("notebook_path") ?? Input("path"),
            Truncate(Input("command"), CommandLimit),
            Input("pattern") ?? Input("query") ?? Input("url"),
            Truncate(message, MessageLimit),
            Str(root, "notification_type"),
            Str(root, "error"),
            root.TryGetProperty("is_interrupt", out var ii) && ii.ValueKind == JsonValueKind.True,
            Input("plan"),
            ancestry);
    }

    public static string? Truncate(string? text, int limit)
    {
        if (text is null)
        {
            return null;
        }

        var single = text.ReplaceLineEndings(" ").Trim();
        return single.Length <= limit ? single : string.Concat(single.AsSpan(0, limit - 1), "…");
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>Sentence-case verbs for what an agent is doing (DESIGN.md §8 copy rules).</summary>
public static class AgentVerbs
{
    public static string For(AgentEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var file = e.Path is null ? null : System.IO.Path.GetFileName(e.Path.TrimEnd('/', '\\'));
        return e.ToolName switch
        {
            "Read" => $"Reading {file ?? "a file"}",
            "Edit" or "MultiEdit" or "NotebookEdit" => $"Editing {file ?? "a file"}",
            "Write" => $"Writing {file ?? "a file"}",
            "Grep" => $"Searching for {Short(e.Pattern) ?? "text"}",
            "Glob" => $"Finding {Short(e.Pattern) ?? "files"}",
            "Bash" or "PowerShell" => $"Running {Short(e.Command) ?? "a command"}",
            "WebFetch" => $"Reading {Host(e.Pattern) ?? "a web page"}",
            "WebSearch" => "Searching the web",
            "Task" or "Agent" => "Running a subagent",
            "TodoWrite" => "Updating the plan",
            "AskUserQuestion" => "Asking you a question",
            "ExitPlanMode" => "Proposing a plan",
            null => "Working",
            var tool => $"Using {tool}",
        };
    }

    private static string? Short(string? text) => AgentEvent.Truncate(text, 48);

    private static string? Host(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null;
}
