using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class UsageAlertsTests
{
    private static SystemSample S(double seconds, double cpu, double ram = 50) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(seconds), cpu, [], null, ram, 0, 0, 0, 0, null, null, []);

    private static List<UsageAlert> Run(UsageAlerts alerts, IEnumerable<(double At, double Cpu)> samples) =>
        [.. samples.SelectMany(s => alerts.Feed(S(s.At, s.Cpu)))];

    [Fact]
    public void Thirty_seconds_above_ninety_gives_one_alert()
    {
        var alerts = new UsageAlerts();
        var fired = Run(alerts, Enumerable.Range(0, 20).Select(i => (i * 5.0, 95.0)));
        fired.Count.ShouldBe(1);
        fired[0].Title.ShouldBe("CPU at 95%");
    }

    [Fact]
    public void A_short_spike_gives_nothing()
    {
        var alerts = new UsageAlerts();
        Run(alerts, [(0, 99), (10, 99), (20, 99), (25, 40), (30, 99), (40, 99)]).ShouldBeEmpty();
    }

    [Fact]
    public void Hovering_around_the_threshold_is_one_episode()
    {
        var alerts = new UsageAlerts([new(Metrics.Cpu, 90, TimeSpan.FromSeconds(30), TimeSpan.Zero)]);
        var samples = Enumerable.Range(0, 60).Select(i => (i * 5.0, i % 8 == 7 ? 85.0 : 95.0));
        Run(alerts, samples).Count.ShouldBe(1);
    }

    [Fact]
    public void A_new_episode_after_the_cooldown_alerts_again()
    {
        var alerts = new UsageAlerts();
        var first = Enumerable.Range(0, 8).Select(i => (i * 5.0, 95.0));
        var calm = Enumerable.Range(8, 4).Select(i => (i * 5.0, 30.0));
        var soon = Enumerable.Range(12, 10).Select(i => (i * 5.0, 95.0));
        var later = Enumerable.Range(200, 10).Select(i => (i * 5.0, 95.0));
        Run(alerts, first.Concat(calm).Concat(soon).Concat(calm.Select(c => (c.Item1 + 900, 30.0))).Concat(later)).Count.ShouldBe(2);
    }

    [Fact]
    public void Each_metric_has_its_own_episode()
    {
        var alerts = new UsageAlerts();
        var fired = Enumerable.Range(0, 10).SelectMany(i => alerts.Feed(S(i * 5, 95, ram: 95))).ToList();
        fired.Select(a => a.Metric).ShouldBe([Metrics.Cpu, Metrics.Ram], ignoreOrder: true);
    }
}
