using Islet.Core.Ipc;

namespace Islet.Core.Agents;

public enum AgentState
{
    Idle,
    Working,
    NeedsInput,
    Done,
    Error,
}

/// <summary>One agent session as the island shows it (AGT-05…10).</summary>
public sealed record AgentSession(
    string Id,
    string Agent,
    string? Cwd,
    AgentState State,
    string Action,
    string? Detail,
    DateTimeOffset StartedAt,
    DateTimeOffset LastEventAt,
    string? LastMessage,
    string? LastError,
    IReadOnlyList<AncestorProcess> Ancestry)
{
    /// <summary>Folder name of the working directory, e.g. "agent-playground".</summary>
    public string Project => Cwd is null ? Agent : System.IO.Path.GetFileName(Cwd.TrimEnd('/', '\\'));
}

/// <summary>
/// Turns hook events into session state. Async hooks can arrive out of order, so a PostToolUse
/// that lands before its PreToolUse is remembered by tool_use_id and the late PreToolUse is ignored.
/// Thread-safe; <see cref="Changed"/> fires on the caller's thread.
/// </summary>
public sealed class AgentSessionTracker
{
    private static readonly TimeSpan CompletedMemory = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, AgentSession> _sessions = [];
    private readonly Dictionary<string, string> _currentToolUse = [];
    private readonly Dictionary<string, DateTimeOffset> _completedToolUses = [];

    public event EventHandler<AgentSession>? Changed;

    public event EventHandler<string>? Ended;

    public IReadOnlyList<AgentSession> Sessions
    {
        get
        {
            lock (_gate)
            {
                return [.. _sessions.Values.OrderByDescending(s => s.LastEventAt)];
            }
        }
    }

    public AgentSession? Get(string id)
    {
        lock (_gate)
        {
            return _sessions.GetValueOrDefault(id);
        }
    }

    public AgentSession? Apply(AgentEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        AgentSession? updated;
        lock (_gate)
        {
            if (e.Name == "SessionEnd")
            {
                _sessions.Remove(e.SessionId);
                _currentToolUse.Remove(e.SessionId);
                updated = null;
            }
            else
            {
                var session = _sessions.GetValueOrDefault(e.SessionId)
                    ?? new AgentSession(e.SessionId, e.Agent, e.Cwd, AgentState.Idle, "Ready", null, e.At, e.At, null, null, e.Ancestry);
                updated = Next(session, e) with
                {
                    LastEventAt = e.At > session.LastEventAt ? e.At : session.LastEventAt,
                    Cwd = e.Cwd ?? session.Cwd,
                    Ancestry = e.Ancestry.Count > 0 ? e.Ancestry : session.Ancestry,
                };
                _sessions[e.SessionId] = updated;
            }

            foreach (var old in _completedToolUses.Where(kv => e.At - kv.Value > CompletedMemory).Select(kv => kv.Key).ToList())
            {
                _completedToolUses.Remove(old);
            }
        }

        if (updated is null)
        {
            Ended?.Invoke(this, e.SessionId);
        }
        else
        {
            Changed?.Invoke(this, updated);
        }

        return updated;
    }

    private AgentSession Next(AgentSession s, AgentEvent e)
    {
        switch (e.Name)
        {
            case "SessionStart":
                return s with { State = AgentState.Idle, Action = "Ready" };
            case "UserPromptSubmit":
                return s with { State = AgentState.Working, Action = "Thinking", Detail = null, LastError = null };
            case "PreToolUse":
                if (e.ToolUseId is { } id && _completedToolUses.ContainsKey(id))
                {
                    return s; // Arrived after its PostToolUse.
                }

                if (e.ToolUseId is not null)
                {
                    _currentToolUse[e.SessionId] = e.ToolUseId;
                }

                return s with { State = AgentState.Working, Action = AgentVerbs.For(e), Detail = e.Command ?? e.Path ?? e.Pattern };
            case "PostToolUse" or "PostToolUseFailure":
                if (e.ToolUseId is { } done)
                {
                    _completedToolUses[done] = e.At;
                }

                var wasCurrent = e.ToolUseId is null || _currentToolUse.GetValueOrDefault(e.SessionId) == e.ToolUseId;
                var failed = e.Name == "PostToolUseFailure" && !e.IsInterrupt;
                var next = failed ? s with { LastError = $"{e.ToolName ?? "A tool"} failed" } : s;
                return wasCurrent && s.State == AgentState.Working ? next with { Action = "Thinking", Detail = null } : next;
            case "PermissionRequest":
                return s with { State = AgentState.NeedsInput, Action = $"Waiting for permission: {e.ToolName ?? "a tool"}", Detail = e.Command ?? e.Path };
            case "Notification":
                return e.NotificationType switch
                {
                    "permission_prompt" or "idle_prompt" or "agent_needs_input" or "elicitation_dialog" =>
                        s with { State = AgentState.NeedsInput, Action = e.NotificationType == "idle_prompt" ? "Waiting for you" : "Needs your input", Detail = e.Message },
                    "agent_completed" => s with { State = AgentState.Done, Action = "Done" },
                    _ => s,
                };
            case "Stop":
                return s with { State = AgentState.Done, Action = "Done", Detail = null, LastMessage = e.Message };
            case "StopFailure":
                return s with { State = AgentState.Error, Action = "Stopped with an error", LastError = e.Error ?? "unknown", Detail = e.Message };
            default:
                return s;
        }
    }
}
