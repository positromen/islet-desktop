using System.Diagnostics;
using Islet.Core.SystemStatus;
using Islet.Platform.SystemInfo;

namespace Islet.Platform.Tests.SystemInfo;

/// <summary>SYS-06/07 on the real machine: a CPU-burning child process shows up near the top within two samples.</summary>
public class ProcessSnapshotsTests
{
    [Fact]
    public async Task A_busy_process_ranks_near_the_top()
    {
        using var burner = System.Diagnostics.Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"$end=(Get-Date).AddSeconds(8); while((Get-Date) -lt $end){}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        try
        {
            await Task.Delay(800, TestContext.Current.CancellationToken);
            IReadOnlyList<ProcessUsage> top = [];
            for (var sample = 0; sample < 2; sample++)
            {
                var before = ProcessSnapshots.Take();
                await Task.Delay(1000, TestContext.Current.CancellationToken);
                var now = ProcessSnapshots.Take();
                top = ProcessRanking.Top(before, now, TimeSpan.FromSeconds(1), Environment.ProcessorCount, ProcessMetric.Cpu);
                if (top.Take(3).Any(p => p.Name.Equals("powershell", StringComparison.OrdinalIgnoreCase)))
                {
                    break;
                }
            }

            top.Take(3).Select(p => p.Name).ShouldContain(n => n.Equals("powershell", StringComparison.OrdinalIgnoreCase), string.Join(", ", top.Select(p => $"{p.Name} {p.CpuPercent:0.0}%")));
        }
        finally
        {
            if (!burner.HasExited)
            {
                burner.Kill();
            }
        }
    }

    [Fact]
    public void Running_apps_have_names() =>
        ProcessSnapshots.Apps().ShouldAllBe(a => !string.IsNullOrWhiteSpace(a.Name) && a.Windows > 0);
}
