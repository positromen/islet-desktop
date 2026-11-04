namespace Islet.Core.SystemStatus;

/// <summary>SYS-17: one rule — a metric above a threshold for a sustained time.</summary>
public sealed record UsageRule(string Metric, double Threshold, TimeSpan Sustain, TimeSpan Cooldown);

/// <summary>An alert for one high-use episode.</summary>
public sealed record UsageAlert(string Metric, string Title, double Value);

/// <summary>
/// SYS-17: one alert per episode, no spam. An episode starts when a metric stays at or above its
/// threshold for the sustain time; it ends only when the metric drops 10 points below the
/// threshold; a new episode alerts again only after the cooldown.
/// </summary>
public sealed class UsageAlerts
{
    public const double Hysteresis = 10;

    public static IReadOnlyList<UsageRule> Defaults { get; } =
    [
        new(Metrics.Cpu, 90, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10)),
        new(Metrics.Gpu, 90, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10)),
        new(Metrics.Ram, 90, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10)),
    ];

    private readonly IReadOnlyList<UsageRule> _rules;
    private readonly Dictionary<string, DateTimeOffset> _above = [];
    private readonly Dictionary<string, DateTimeOffset> _lastAlert = [];
    private readonly HashSet<string> _inEpisode = [];

    public UsageAlerts(IReadOnlyList<UsageRule>? rules = null) => _rules = rules ?? Defaults;

    public IReadOnlyList<UsageAlert> Feed(SystemSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var alerts = new List<UsageAlert>();
        foreach (var rule in _rules)
        {
            if (Value(rule.Metric, sample) is not { } value)
            {
                continue;
            }

            if (value >= rule.Threshold)
            {
                _above.TryAdd(rule.Metric, sample.At);
                var sustained = sample.At - _above[rule.Metric] >= rule.Sustain;
                var cooled = !_lastAlert.TryGetValue(rule.Metric, out var last) || sample.At - last >= rule.Cooldown;
                if (sustained && cooled && _inEpisode.Add(rule.Metric))
                {
                    _lastAlert[rule.Metric] = sample.At;
                    alerts.Add(new UsageAlert(rule.Metric, Title(rule, value), value));
                }
            }
            else
            {
                _above.Remove(rule.Metric);
                if (value < rule.Threshold - Hysteresis)
                {
                    _inEpisode.Remove(rule.Metric);
                }
            }
        }

        return alerts;
    }

    private static double? Value(string metric, SystemSample s) => metric switch
    {
        Metrics.Cpu => s.CpuPercent,
        Metrics.Gpu => s.GpuPercent,
        Metrics.Ram => s.MemoryPercent,
        Metrics.Disk => s.DiskBusyPercent,
        _ => null,
    };

    private static string Title(UsageRule rule, double value) => rule.Metric switch
    {
        Metrics.Cpu => $"CPU at {value:0}%",
        Metrics.Gpu => $"GPU at {value:0}%",
        Metrics.Ram => $"Memory at {value:0}%",
        _ => $"{rule.Metric} at {value:0}%",
    };
}
