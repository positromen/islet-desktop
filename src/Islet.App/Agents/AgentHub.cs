using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Ipc;
using Islet.Platform.Windows;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// Receives every agent hook event: updates session state, keeps a live "working" activity per
/// session in the island (AGT-05) and hands decision events to the decision broker (task 5).
/// </summary>
public sealed class AgentHub(AgentSessionTracker sessions, AgentHistory history, IActivityEngine activities, TimeProvider time, ILogger<AgentHub> logger) : IAgentEventSink
{
    public const string ActivityPrefix = "agent.";

    /// <summary>Raised on the UI thread after any session changes (for the Agents mode view).</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<AgentSession> Sessions => sessions.Sessions;

    /// <summary>Set by the decision broker (task 5); null = every decision event returns "no decision".</summary>
    public Func<AgentEvent, string, CancellationToken, Task<string?>>? DecisionHandler { get; set; }

    /// <summary>Raised for alerts (task 6): the event plus the session after it.</summary>
    public event EventHandler<(AgentEvent Event, AgentSession? Session)>? EventApplied;

    public async Task<string?> HandleAsync(IpcRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var e = AgentEvent.Parse(request.Agent, request.Payload, request.Ancestry, time.GetUtcNow());
        var session = sessions.Apply(e);
        logger.LogDebug("Agent {Event} {Tool} in {Session}", e.Name, e.ToolName, e.SessionId);
        try
        {
            history.Record(e, session);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            // History is a convenience: a locked or full database must not stop the island.
            logger.LogWarning(ex, "Agent history write failed");
        }

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            UpdateActivity(e, session);
            EventApplied?.Invoke(this, (e, session));
            Changed?.Invoke(this, EventArgs.Empty);
        });

        if (request.WantsDecision && DecisionHandler is { } decide)
        {
            return await decide(e, request.Payload, cancellationToken);
        }

        return null;
    }

    /// <summary>AGT-15/16: bring the session's terminal or editor to the front.</summary>
    public string? Focus(string sessionId) =>
        sessions.Get(sessionId) is { } s ? TerminalFocus.Focus(s.Ancestry) : null;

    private void UpdateActivity(AgentEvent e, AgentSession? session)
    {
        var id = ActivityPrefix + e.SessionId;
        if (session is null || session.State is AgentState.Done or AgentState.Error or AgentState.Idle)
        {
            activities.Dismiss(id);
            return;
        }

        // Working: a quiet, persistent status; needing input is louder (the decision card is separate).
        var needsInput = session.State == AgentState.NeedsInput;
        activities.Post(new ActivityRequest(
            id,
            "agent",
            needsInput ? ActivityPriority.High : ActivityPriority.Low,
            session.Action,
            session.Project,
            needsInput ? "" : "",
            needsInput ? "#FFB020" : null,
            Duration: null,
            CoalesceKey: id,
            Busy: !needsInput));
    }
}
