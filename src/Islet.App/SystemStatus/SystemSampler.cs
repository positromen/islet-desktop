using System.Windows;
using Islet.Core.SystemStatus;
using Islet.Platform.SystemInfo;
using Microsoft.Extensions.Logging;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-18 / SPEC §3.5: one shared sampler. Views and the compact readings say how often they
/// want samples (<see cref="Demand"/>); it reads at the fastest demand on a pool thread and stops
/// when nobody shows a reading. <see cref="Sampled"/> is raised on the UI thread.
/// </summary>
public sealed class SystemSampler(ILogger<SystemSampler> logger) : IDisposable
{
    private readonly SampleDemand _demand = new();
    private readonly Lock _gate = new();
    private SystemReaders? _readers;
    private Timer? _timer;
    private bool _logged;
    private int _reading;

    public event EventHandler<SystemSample>? Sampled;

    public SystemSample? Latest { get; private set; }

    public TimeSpan? Interval => _demand.Interval;

    /// <summary>Asks for samples every <paramref name="interval"/> (null withdraws the demand).</summary>
    public void Demand(string owner, TimeSpan? interval)
    {
        lock (_gate)
        {
            if (!_demand.Set(owner, interval))
            {
                return;
            }

            if (_demand.Interval is { } every)
            {
                _readers ??= new SystemReaders();
                _timer ??= new Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
                _timer.Change(TimeSpan.Zero, every);
                logger.LogDebug("System sampler every {Interval} s", every.TotalSeconds);
            }
            else
            {
                _timer?.Change(Timeout.Infinite, Timeout.Infinite);
                logger.LogDebug("System sampler stopped (nothing shows a reading)");
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _readers?.Dispose();
            _readers = null;
        }
    }

    private void Tick()
    {
        // A slow read (PDH can take a few milliseconds) never overlaps the next one.
        if (Interlocked.Exchange(ref _reading, 1) == 1)
        {
            return;
        }

        try
        {
            SystemSample sample;
            lock (_gate)
            {
                if (_readers is null || _demand.Interval is null)
                {
                    return;
                }

                sample = _readers.Read(DateTimeOffset.UtcNow);
            }

            if (!_logged && sample.CorePercents.Count > 0)
            {
                _logged = true;
                logger.LogInformation(
                    "System: CPU {Cpu:0}%, GPU {Gpu}, RAM {Ram:0}% of {Total}, {Cores} cores, {Drives} drives",
                    sample.CpuPercent, sample.GpuPercent is { } g ? $"{g:0}%" : "n/a", sample.MemoryPercent, Metrics.Size(sample.MemoryTotalBytes), sample.CorePercents.Count, sample.Drives.Count);
            }

            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                Latest = sample;
                Sampled?.Invoke(this, sample);
            });
        }
        finally
        {
            Interlocked.Exchange(ref _reading, 0);
        }
    }
}
