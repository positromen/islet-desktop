using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class ProcessRankingTests
{
    private static ProcessReading P(int id, string name, double cpuSeconds, long mb = 100) =>
        new(id, name, TimeSpan.FromSeconds(cpuSeconds), mb << 20, null);

    [Fact]
    public void Cpu_percent_is_cpu_time_over_elapsed_times_cores()
    {
        var before = new[] { P(10, "burn", 1.0), P(11, "idle", 5.0) };
        var now = new[] { P(10, "burn", 3.0), P(11, "idle", 5.1) };
        var top = ProcessRanking.Top(before, now, TimeSpan.FromSeconds(2), cores: 4, ProcessMetric.Cpu);
        top[0].Name.ShouldBe("burn");
        top[0].CpuPercent.ShouldBe(25, 0.01); // one core of four, fully busy
        top[1].CpuPercent.ShouldBe(1.25, 0.01);
    }

    [Fact]
    public void A_browsers_processes_make_one_row()
    {
        var before = new[] { P(20, "chrome", 1), P(21, "chrome", 1), P(22, "code", 1) };
        var now = new[] { P(20, "chrome", 1.5, 300), P(21, "Chrome", 1.5, 200), P(22, "code", 1.2, 400) };
        var top = ProcessRanking.Top(before, now, TimeSpan.FromSeconds(1), cores: 1, ProcessMetric.Cpu);
        top[0].Name.ShouldBe("chrome");
        top[0].Processes.ShouldBe(2);
        top[0].CpuPercent.ShouldBe(100, 0.01);
        ProcessRanking.Top(before, now, TimeSpan.FromSeconds(1), 1, ProcessMetric.Memory)[0].PrivateBytes.ShouldBe(500L << 20);
    }

    [Fact]
    public void New_processes_count_from_zero_and_system_processes_are_left_out()
    {
        var before = new[] { P(4, "System", 100) };
        var now = new[] { P(4, "System", 200), P(30, "fresh", 50) };
        var top = ProcessRanking.Top(before, now, TimeSpan.FromSeconds(1), 8, ProcessMetric.Cpu);
        top.Single().Name.ShouldBe("fresh");
        top.Single().CpuPercent.ShouldBe(0);
    }

    [Fact]
    public void At_most_five_rows()
    {
        var many = Enumerable.Range(10, 20).Select(i => P(i, $"app{i}", i)).ToList();
        ProcessRanking.Top(many, many, TimeSpan.FromSeconds(1), 8, ProcessMetric.Memory).Count.ShouldBe(5);
    }
}
