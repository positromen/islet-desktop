using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class SamplingTests
{
    [Fact]
    public void The_fastest_demand_wins_and_none_means_stopped()
    {
        var demand = new SampleDemand();
        demand.Interval.ShouldBeNull();
        demand.Set("compact", TimeSpan.FromSeconds(4)).ShouldBeTrue();
        demand.Set("status-mode", TimeSpan.FromSeconds(1)).ShouldBeTrue();
        demand.Interval.ShouldBe(TimeSpan.FromSeconds(1));
        demand.Set("compact", TimeSpan.FromSeconds(4)).ShouldBeFalse();
        demand.Set("status-mode", null).ShouldBeTrue();
        demand.Interval.ShouldBe(TimeSpan.FromSeconds(4));
        demand.Set("compact", null);
        demand.Interval.ShouldBeNull();
    }

    [Theory]
    [InlineData(1, 1, 4)]
    [InlineData(0.1, 0.5, 3)]
    [InlineData(5, 5, 10)]
    [InlineData(30, 10, 10)]
    public void Rates_follow_the_refresh_setting(double setting, double expanded, double compact)
    {
        SampleDemand.Expanded(setting).ShouldBe(TimeSpan.FromSeconds(expanded));
        SampleDemand.Compact(setting).ShouldBe(TimeSpan.FromSeconds(compact));
    }

    [Fact]
    public void Counter_resets_are_not_spikes()
    {
        Rates.PerSecond(1_000, 3_000, 2).ShouldBe(1_000);
        Rates.PerSecond(5_000, 1_000, 1).ShouldBe(0);
        Rates.PerSecond(1, 2, 0).ShouldBe(0);
    }

    [Fact]
    public void Gpu_is_the_busiest_engine_summed_over_processes()
    {
        var engines = new[]
        {
            ("pid_100_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 20.0),
            ("pid_200_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 15.0),
            ("pid_200_luid_0x0_0xA_phys_0_eng_4_engtype_VideoDecode", 50.0),
            ("pid_300_luid_0x0_0xB_phys_0_eng_0_engtype_3D", 5.0),
        };
        GpuEngines.Utilization(engines).ShouldBe(50);
        GpuEngines.Utilization([("pid_1_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 70.0), ("pid_2_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 60.0)]).ShouldBe(100);
        GpuEngines.Utilization([]).ShouldBeNull();
    }

    [Fact]
    public void Cores_come_in_order_without_totals()
    {
        var rows = new[] { ("0,_Total", 50.0), ("_Total", 50.0), ("0,10", 7.0), ("0,2", 3.0), ("0,0", 1.0), ("0,1", 2.0) };
        GpuEngines.Cores(rows).ShouldBe([1.0, 2.0, 3.0, 7.0]);
    }

    [Fact]
    public void Compact_readings_and_units()
    {
        var s = new SystemSample(DateTimeOffset.UnixEpoch, 12.4, [], null, 48.2, 8L << 30, 16L << 30, 1_000, 1_250_000, 3.0, 0, []);
        Metrics.Compact(Metrics.Cpu, s).ShouldBe("CPU 12%");
        Metrics.Compact(Metrics.Ram, s).ShouldBe("RAM 48%");
        Metrics.Compact(Metrics.Net, s).ShouldBe("↓ 1.3 MB/s");
        Metrics.Compact(Metrics.Gpu, s).ShouldBeNull();
        Metrics.Size(512L << 30).ShouldBe("512 GB");
        Metrics.Rate(820_000).ShouldBe("820 KB/s");
    }

    [Fact]
    public void Settings_clamp_and_drop_unknown_or_duplicate_metrics()
    {
        var s = new StatusSettings { RefreshSeconds = 0, CompactFirst = "cpu", CompactSecond = "cpu" }.Normalized();
        (s.RefreshSeconds, s.CompactFirst, s.CompactSecond).ShouldBe((0.5, "cpu", (string?)null));
        new StatusSettings { CompactFirst = "fans" }.Normalized().CompactFirst.ShouldBeNull();
    }
}
