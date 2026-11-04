namespace Islet.Core.SystemStatus;

/// <summary>One process at one moment: total CPU time so far and private bytes.</summary>
public readonly record struct ProcessReading(int Id, string Name, TimeSpan CpuTime, long PrivateBytes, string? ExePath);

/// <summary>SYS-07: one row of the top list — an app (its processes summed), CPU % of the whole machine, private bytes.</summary>
public sealed record ProcessUsage(string Name, int Processes, double CpuPercent, long PrivateBytes, string? ExePath);

public enum ProcessMetric
{
    Cpu,
    Memory,
}

/// <summary>
/// SYS-07: CPU % from two snapshots (CPU time used between them over elapsed time × logical
/// cores, as Task Manager counts it), grouped by process name so a browser's many processes make
/// one row. A process that started between the snapshots counts from zero; one that ended drops out.
/// </summary>
public static class ProcessRanking
{
    public static IReadOnlyList<ProcessUsage> Top(
        IReadOnlyList<ProcessReading> before, IReadOnlyList<ProcessReading> now, TimeSpan elapsed, int cores, ProcessMetric metric, int count = 5)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        var previous = before.ToDictionary(p => p.Id, p => p.CpuTime);
        var capacity = elapsed.TotalSeconds * Math.Max(1, cores);
        return [.. now
            .Where(p => p.Id > 4) // the Idle and System processes aren't apps
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var used = g.Sum(p => Math.Max(0, (p.CpuTime - previous.GetValueOrDefault(p.Id, p.CpuTime)).TotalSeconds));
                return new ProcessUsage(g.First().Name, g.Count(), capacity <= 0 ? 0 : Math.Min(100, 100 * used / capacity), g.Sum(p => p.PrivateBytes), g.Select(p => p.ExePath).FirstOrDefault(x => x is not null));
            })
            .OrderByDescending(u => metric == ProcessMetric.Cpu ? u.CpuPercent : u.PrivateBytes)
            .ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .Take(count)];
    }
}

/// <summary>SYS-06: an app with at least one window in Alt+Tab.</summary>
public sealed record RunningApp(string Name, int Windows, string? ExePath);
