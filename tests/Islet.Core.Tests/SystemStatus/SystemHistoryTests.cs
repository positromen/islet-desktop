using Islet.Core.Storage;
using Islet.Core.SystemStatus;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.SystemStatus;

public sealed class SystemHistoryTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);
    private readonly TempDirectory _temp = new();
    private readonly SystemHistory _history;

    public SystemHistoryTests()
    {
        var db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        _history = new SystemHistory(db);
    }

    public void Dispose() => _temp.Dispose();

    private static SystemSample S(DateTimeOffset at, double cpu, double? gpu = null) =>
        new(at, cpu, [], gpu, 50, 0, 0, 100, 200, null, null, []);

    [Fact]
    public void A_minute_of_samples_becomes_one_averaged_row()
    {
        var aggregator = new MinuteAggregator();
        aggregator.Feed(S(Noon, 10, 40)).ShouldBeNull();
        aggregator.Feed(S(Noon.AddSeconds(20), 20)).ShouldBeNull();
        aggregator.Feed(S(Noon.AddSeconds(40), 30, 60)).ShouldBeNull();
        var row = aggregator.Feed(S(Noon.AddMinutes(1), 90))!;
        row.Minute.ShouldBe(Noon);
        row.Cpu.ShouldBe(20);
        row.Gpu.ShouldBe(50); // only the samples that had a GPU reading
        row.Memory.ShouldBe(50);
    }

    [Fact]
    public void Rows_round_trip_and_a_day_is_kept()
    {
        _history.Record(new MinuteRow(Noon.AddHours(-30), 1, null, 10, 0, 0));
        _history.Record(new MinuteRow(Noon.AddMinutes(-2), 12.5, 3, 61, 100, 2000));
        _history.Record(new MinuteRow(Noon.AddMinutes(-1), 14, null, 62, 100, 2000));

        _history.Prune(Noon).ShouldBe(1);
        var rows = _history.Since(Noon.AddHours(-1));
        rows.Count.ShouldBe(2);
        rows[0].Cpu.ShouldBe(12.5);
        rows[0].Gpu.ShouldBe(3);
        rows[1].Gpu.ShouldBeNull();
        rows[0].Minute.ShouldBe(Noon.AddMinutes(-2));
    }

    [Fact]
    public void Recording_the_same_minute_twice_keeps_one_row()
    {
        _history.Record(new MinuteRow(Noon, 10, null, 50, 0, 0));
        _history.Record(new MinuteRow(Noon, 20, null, 50, 0, 0));
        _history.Since(Noon.AddMinutes(-1)).Single().Cpu.ShouldBe(20);
    }
}
