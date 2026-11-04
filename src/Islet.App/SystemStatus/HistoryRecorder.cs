using Islet.Core.SystemStatus;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-15: keeps the dashboard's day of history. Asks the shared sampler for a reading every 10 s,
/// averages each minute and writes one row a minute on a pool thread; prunes rows older than a day
/// once an hour.
/// </summary>
public sealed class HistoryRecorder(SystemSampler sampler, SystemHistory history, TimeProvider time, ILogger<HistoryRecorder> logger) : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    private const string Owner = "history";
    private static readonly TimeSpan PruneEvery = TimeSpan.FromHours(1);

    private readonly MinuteAggregator _aggregator = new();
    private DateTimeOffset _lastPrune = DateTimeOffset.MinValue;

    /// <summary>Raised on a pool thread after a minute row is written.</summary>
    public event EventHandler<MinuteRow>? Recorded;

    public void Start()
    {
        sampler.Sampled += OnSampled;
        sampler.Demand(Owner, Every);
    }

    public void Dispose()
    {
        sampler.Sampled -= OnSampled;
        sampler.Demand(Owner, null);
    }

    private void OnSampled(object? sender, SystemSample sample)
    {
        if (_aggregator.Feed(sample) is not { } row)
        {
            return;
        }

        var now = time.GetUtcNow();
        var prune = now - _lastPrune >= PruneEvery;
        if (prune)
        {
            _lastPrune = now;
        }

        _ = Task.Run(() => Write(row, prune ? now : null));
    }

    private void Write(MinuteRow row, DateTimeOffset? pruneAt)
    {
        try
        {
            history.Record(row);
            if (pruneAt is { } at)
            {
                var removed = history.Prune(at);
                logger.LogDebug("System history: {Removed} rows older than a day removed", removed);
            }

            Recorded?.Invoke(this, row);
        }
        catch (SqliteException ex)
        {
            logger.LogWarning(ex, "System history write failed");
        }
    }
}
