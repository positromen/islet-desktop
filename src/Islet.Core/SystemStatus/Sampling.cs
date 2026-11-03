using System.Globalization;

namespace Islet.Core.SystemStatus;

/// <summary>
/// SYS-18 / SPEC §3.5: who wants samples and how often. The sampler runs at the fastest demand and
/// stops when there is none (nothing on screen shows a reading).
/// </summary>
public sealed class SampleDemand
{
    private readonly Dictionary<string, TimeSpan> _demands = [];

    public TimeSpan? Interval => _demands.Count == 0 ? null : _demands.Values.Min();

    /// <summary>Sets (or with null clears) one owner's demand; returns true when the effective interval changed.</summary>
    public bool Set(string owner, TimeSpan? interval)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        var before = Interval;
        if (interval is { } i)
        {
            _demands[owner] = i;
        }
        else
        {
            _demands.Remove(owner);
        }

        return before != Interval;
    }

    /// <summary>The open Status mode refreshes at the setting; compact readings at 4× that, between 3 and 10 s.</summary>
    public static TimeSpan Expanded(double refreshSeconds) => TimeSpan.FromSeconds(Math.Clamp(refreshSeconds, StatusSettings.MinRefresh, StatusSettings.MaxRefresh));

    public static TimeSpan Compact(double refreshSeconds) => TimeSpan.FromSeconds(Math.Clamp(refreshSeconds * 4, 3, 10));
}

/// <summary>Counter deltas to per-second rates. A counter that went backwards (reset, interface gone) gives 0, not a spike.</summary>
public static class Rates
{
    public static double PerSecond(ulong before, ulong now, double seconds) =>
        seconds <= 0 || now < before ? 0 : (now - before) / seconds;
}

/// <summary>
/// SYS-02: GPU utilisation the way Task Manager reports it. PDH gives one value per process ×
/// engine ("pid_1234_luid_0x0_0x1234_phys_0_eng_0_engtype_3D"); values are summed per physical
/// engine and the busiest engine is the GPU's figure.
/// </summary>
public static class GpuEngines
{
    public static double? Utilization(IEnumerable<(string Instance, double Value)> engines)
    {
        ArgumentNullException.ThrowIfNull(engines);
        var perEngine = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (instance, value) in engines)
        {
            var at = instance.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                continue;
            }

            // Strip the pid: what remains names one engine of one adapter.
            var engine = instance[at..];
            perEngine[engine] = perEngine.GetValueOrDefault(engine) + Math.Max(0, value);
        }

        return perEngine.Count == 0 ? null : Math.Min(100, perEngine.Values.Max());
    }

    /// <summary>Per-core rows from "Processor Information(*)": "0,3" style instances only, in order (no totals).</summary>
    public static IReadOnlyList<double> Cores(IEnumerable<(string Instance, double Value)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return [.. rows
            .Where(r => !r.Instance.Contains("_Total", StringComparison.OrdinalIgnoreCase) && r.Instance.Contains(',', StringComparison.Ordinal))
            .Select(r => (Key: Key(r.Instance), Value: Math.Clamp(r.Value, 0, 100)))
            .OrderBy(r => r.Key.Group).ThenBy(r => r.Key.Index)
            .Select(r => r.Value)];
    }

    private static (int Group, int Index) Key(string instance)
    {
        var parts = instance.Split(',');
        return (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var g) ? g : 0,
            int.TryParse(parts[^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0);
    }
}
