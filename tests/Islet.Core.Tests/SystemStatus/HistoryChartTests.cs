using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class HistoryChartTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private static MinuteRow Row(int minute, double cpu, double? gpu = null) => new(Start.AddMinutes(minute), cpu, gpu, 50, 0, 0);

    [Fact]
    public void Points_span_the_width_and_height()
    {
        MinuteRow[] rows = [Row(0, 0), Row(1, 50), Row(2, 100)];
        var segment = HistoryChart.Segments(rows, r => r.Cpu, Start, Start.AddMinutes(2), 600, 100, 100).Single();
        segment.ShouldBe([new ChartPoint(0, 100), new ChartPoint(300, 50), new ChartPoint(600, 0)]);
    }

    [Fact]
    public void A_gap_breaks_the_line()
    {
        MinuteRow[] rows = [Row(0, 10), Row(1, 10), Row(2, 10), Row(20, 10), Row(21, 10)];
        var segments = HistoryChart.Segments(rows, r => r.Cpu, Start, Start.AddHours(1), 600, 100, 100);
        segments.Select(s => s.Count).ShouldBe([3, 2]);
    }

    [Fact]
    public void Missing_values_and_rows_outside_the_range_are_skipped()
    {
        MinuteRow[] rows = [Row(-5, 10, 1), Row(0, 10), Row(1, 10, 40), Row(90, 10, 1)];
        var segments = HistoryChart.Segments(rows, r => r.Gpu, Start, Start.AddHours(1), 600, 100, 100);
        segments.Single().ShouldBe([new ChartPoint(10, 60)]);
    }

    [Fact]
    public void Values_above_the_axis_are_clamped()
    {
        var point = HistoryChart.Segments([Row(0, 250)], r => r.Cpu, Start, Start.AddHours(1), 600, 100, 100).Single().Single();
        point.Y.ShouldBe(0);
    }

    [Fact]
    public void Stats_ignore_missing_values()
    {
        HistoryChart.Stats([Row(0, 10, 20), Row(1, 30), Row(2, 50, 60)], r => r.Gpu).ShouldBe(new SeriesStats(40, 60));
        HistoryChart.Stats([Row(0, 10)], r => r.Gpu).ShouldBeNull();
    }

    [Theory]
    [InlineData(0, 2000)]
    [InlineData(1500, 2000)]
    [InlineData(3_000_000, 5_000_000)]
    [InlineData(10_000, 10_000)]
    public void Rate_axis_rounds_up_to_a_nice_step(double peak, double max) => HistoryChart.NiceMax(peak).ShouldBe(max);
}
