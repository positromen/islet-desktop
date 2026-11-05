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
public sealed class SystemSampler(SensorHelper sensors, ILogger<SystemSampler> logger) : IDisposable
{
    private readonly SampleDemand _demand = new();
    private readonly HashSet<string> _temperatureOwners = [];
    private readonly Lock _gate = new();
    private SystemReaders? _readers;
    private Timer? _timer;
    private bool _logged;
    private int _reading;
    private int _slowdown = 1;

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
                _timer.Change(TimeSpan.Zero, every * _slowdown);
                logger.LogDebug("System sampler every {Interval} s", every.TotalSeconds);
            }
            else
            {
                _timer?.Change(Timeout.Infinite, Timeout.Infinite);
                logger.LogDebug("System sampler stopped (nothing shows a reading)");
            }
        }
    }

    /// <summary>PLT-20: battery saver reads <paramref name="factor"/> times less often.</summary>
    public void SetSlowdown(int factor)
    {
        lock (_gate)
        {
            _slowdown = Math.Max(1, factor);
            if (_timer is not null && _demand.Interval is { } every)
            {
                _timer.Change(every * _slowdown, every * _slowdown);
            }
        }
    }

    /// <summary>
    /// Asks for temperatures in the samples while <paramref name="on"/>. Only views that show them
    /// ask, and only while on screen, so the GPU is queried no more than needed.
    /// </summary>
    public void WantTemperatures(string owner, bool on)
    {
        lock (_gate)
        {
            _ = on ? _temperatureOwners.Add(owner) : _temperatureOwners.Remove(owner);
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

                sample = _readers.Read(DateTimeOffset.UtcNow, temperatures: _temperatureOwners.Count > 0);
            }

            if (sensors.Report?.CpuCelsius is { } celsius)
            {
                sample = sample with { CpuCelsius = celsius };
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
