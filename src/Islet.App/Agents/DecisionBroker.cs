using System.Windows;
using Islet.App.Island;
using Islet.Core.Agents;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// AGT-12/13/14: turns decision events into cards under the island, one at a time. The owner's
/// button press is the only way an allow is ever returned; everything else is "no decision".
/// </summary>
public sealed class DecisionBroker(AgentHub hub, AgentSessionTracker sessions, IslandController island, ISettingsService settings, DecisionScheduler scheduler, AgentHistory history, TimeProvider time, ILogger<DecisionBroker> logger) : IDisposable
{
    private DecisionCardWindow? _open;

    /// <summary>Raised on the UI thread with the kind of answer ("approved", "denied", "terminal"…), never its content.</summary>
    public event EventHandler<string>? Decided;

    public void Start()
    {
        hub.DecisionHandler = DecideAsync;
        island.StateChanged += OnIslandStateChanged;
    }

    public void Dispose()
    {
        hub.DecisionHandler = null;
        island.StateChanged -= OnIslandStateChanged;
        _open?.Close();
    }

    // The island expanding under an open card pushes the card clear of it, and back when it collapses.
    private void OnIslandStateChanged(object? sender, EventArgs e)
    {
        if (_open is { } card)
        {
            Place(card);
        }
    }

    private async Task<string?> DecideAsync(AgentEvent e, string payload, CancellationToken cancellationToken)
    {
        var kind = AgentDecisions.KindOf(e);
        if (kind == DecisionKind.None || Application.Current is not { } app)
        {
            return null;
        }

        var timeout = TimeSpan.FromSeconds(settings.Current.Agents.Normalized().DecisionTimeoutSeconds);
        var deadline = time.GetUtcNow() + timeout;
        var result = await scheduler.RunAsync(token => ShowAsync(app, kind, e, payload, deadline, token), timeout, cancellationToken).ConfigureAwait(false);

        // Log the kind of answer only, never the command, plan or note.
        var outcome = AgentDecisions.OutcomeOf(result);
        logger.LogInformation("Decision {Kind} for {Session}: {Outcome}", kind, e.SessionId, outcome);
        _ = app.Dispatcher.BeginInvoke(() => Decided?.Invoke(this, outcome));
        try
        {
            history.RecordDecision(e.SessionId, kind, outcome);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            logger.LogWarning(ex, "Agent history write failed");
        }

        return result;
    }

    private async Task<string?> ShowAsync(Application app, DecisionKind kind, AgentEvent e, string payload, DateTimeOffset deadline, CancellationToken token)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await app.Dispatcher.InvokeAsync(() =>
        {
            var card = new DecisionCardWindow(island.Palette, result, deadline);
            var session = sessions.Get(e.SessionId);
            switch (kind)
            {
                case DecisionKind.Permission:
                    card.ShowPermission(session, e);
                    break;
                case DecisionKind.Question:
                    card.ShowQuestions(session, payload);
                    break;
                default:
                    card.ShowPlan(session, e);
                    break;
            }

            card.Closed += (_, _) => _open = _open == card ? null : _open;
            Place(card);
            _open = card;
            card.Show();
        });

        using (token.Register(() => app.Dispatcher.BeginInvoke(() => _open?.Close())))
        {
            return await result.Task.ConfigureAwait(false);
        }
    }

    private void Place(DecisionCardWindow card)
    {
        if (island.CardAnchor() is not var (display, edge, extent))
        {
            card.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        (card.Left, card.Top) = CardPlacement.For(display, edge, extent);
    }
}
