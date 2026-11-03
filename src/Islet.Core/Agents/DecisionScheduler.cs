namespace Islet.Core.Agents;

/// <summary>
/// AGT-12: one decision card at a time, first come first served. The timeout runs from arrival
/// (the hook is already waiting), so a decision queued behind another still answers in time.
/// A timeout or cancellation is "no decision" (null): the terminal prompt takes over.
/// </summary>
public sealed class DecisionScheduler(TimeProvider time)
{
    private readonly Lock _lock = new();
    private Task _tail = Task.CompletedTask;

    public int Waiting { get; private set; }

    /// <summary>Runs <paramref name="show"/> when its turn comes; it must stop when the token is cancelled.</summary>
    public async Task<string?> RunAsync(Func<CancellationToken, Task<string?>> show, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(show);
        var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task previous;
        lock (_lock)
        {
            previous = _tail;
            _tail = turn.Task;
            Waiting++;
        }

        using var timer = new CancellationTokenSource(timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        try
        {
            await previous.WaitAsync(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            return await show(linked.Token).WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            lock (_lock)
            {
                Waiting--;
            }

            turn.TrySetResult();
        }
    }
}
