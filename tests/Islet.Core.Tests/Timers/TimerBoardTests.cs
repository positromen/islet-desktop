using Islet.Core.Storage;
using Islet.Core.Timers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Timers;

public sealed class TimerBoardTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Five = TimeSpan.FromMinutes(5);

    [Fact]
    public void A_timer_counts_down_and_comes_due_at_its_end()
    {
        var state = TimerBoard.Start(TimerBoardState.Empty, Five, null, T0, "a");
        var timer = state.Timers.Single();
        timer.Label.ShouldBe("5 min timer");
        TimerBoard.Clock(timer.Left(T0)).ShouldBe("5:00");
        TimerBoard.Clock(timer.Left(T0.AddSeconds(0.4))).ShouldBe("5:00");
        TimerBoard.Clock(timer.Left(T0.AddSeconds(61))).ShouldBe("3:59");

        TimerBoard.TakeDue(state, T0.AddMinutes(5).AddSeconds(-1)).Done.ShouldBeEmpty();
        var (after, done) = TimerBoard.TakeDue(state, T0.AddMinutes(5));
        done.Single().Id.ShouldBe("a");
        after.Timers.ShouldBeEmpty();
    }

    [Fact]
    public void Pausing_holds_the_time_left_and_resuming_moves_the_end()
    {
        var state = TimerBoard.Start(TimerBoardState.Empty, Five, "Tea", T0, "a");
        state = TimerBoard.Pause(state, "a", T0.AddMinutes(2));
        state.Timers[0].Left(T0.AddHours(1)).ShouldBe(TimeSpan.FromMinutes(3));
        TimerBoard.TakeDue(state, T0.AddHours(1)).Done.ShouldBeEmpty();
        TimerBoard.Soonest(state, T0.AddHours(1)).ShouldBeNull();

        state = TimerBoard.Resume(state, "a", T0.AddHours(1));
        state.Timers[0].EndsAt.ShouldBe(T0.AddHours(1).AddMinutes(3));
    }

    [Fact]
    public void Plus_one_minute_extends_a_running_timer_or_restarts_a_finished_one()
    {
        var state = TimerBoard.Start(TimerBoardState.Empty, Five, null, T0, "a");
        TimerBoard.AddMinute(state, "a", T0).Timers[0].EndsAt.ShouldBe(T0.AddMinutes(6));
        TimerBoard.AddMinute(state, "a", T0.AddMinutes(9)).Timers[0].EndsAt.ShouldBe(T0.AddMinutes(10));
    }

    [Fact]
    public void The_soonest_running_timer_goes_beside_the_pill()
    {
        var state = TimerBoard.Start(TimerBoardState.Empty, TimeSpan.FromMinutes(25), "Focus", T0, "a");
        state = TimerBoard.Start(state, Five, "Tea", T0, "b");
        TimerBoard.Soonest(state, T0)!.Label.ShouldBe("Tea");
    }

    [Fact]
    public void Lengths_are_capped_and_the_board_holds_ten()
    {
        var state = TimerBoardState.Empty;
        for (var i = 0; i < 12; i++)
        {
            state = TimerBoard.Start(state, TimeSpan.FromHours(30), null, T0, $"t{i}");
        }

        state.Timers.Count.ShouldBe(TimerBoard.MaxTimers);
        state.Timers[0].Length.ShouldBe(TimeSpan.FromHours(24));
        TimerBoard.Start(TimerBoardState.Empty, TimeSpan.Zero, null, T0, "x").Timers.ShouldBeEmpty();
    }

    [Fact]
    public void The_stopwatch_banks_time_across_stops_and_records_laps()
    {
        var state = TimerBoard.StartStopwatch(TimerBoardState.Empty, T0);
        state = TimerBoard.Lap(state, T0.AddSeconds(10));
        state = TimerBoard.StopStopwatch(state, T0.AddSeconds(15));
        state.Stopwatch.Elapsed(T0.AddHours(1)).ShouldBe(TimeSpan.FromSeconds(15));
        state = TimerBoard.StartStopwatch(state, T0.AddMinutes(2));
        state = TimerBoard.Lap(state, T0.AddMinutes(2).AddSeconds(5));
        state.Stopwatch.Laps.ShouldBe([TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)]);
        TimerBoard.StopwatchClock(state.Stopwatch.Elapsed(T0.AddMinutes(2).AddSeconds(5.37))).ShouldBe("0:20.3");
        TimerBoard.ResetStopwatch(state).Stopwatch.ShouldBe(Islet.Core.Timers.Stopwatch.Zero);
    }

    [Theory]
    [InlineData(45, "45 s")]
    [InlineData(300, "5 min")]
    [InlineData(3600, "1 h")]
    [InlineData(5400, "1 h 30 min")]
    public void Lengths_read_naturally(int seconds, string text) => TimerBoard.Format(TimeSpan.FromSeconds(seconds)).ShouldBe(text);

    [Fact]
    public void Clocks_switch_to_hours()
    {
        TimerBoard.Clock(TimeSpan.FromSeconds(3723)).ShouldBe("1:02:03");
        TimerBoard.Clock(TimeSpan.Zero).ShouldBe("0:00");
    }

    [Fact]
    public void The_board_survives_a_restart()
    {
        using var temp = new TempDirectory();
        var db = new IsletDatabase(temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        var store = new TimerStore(db);
        store.Load().ShouldBe(TimerBoardState.Empty);

        var state = TimerBoard.Start(TimerBoardState.Empty, Five, "Tea", T0, "a");
        state = TimerBoard.Pause(TimerBoard.Start(state, Five, null, T0, "b"), "b", T0.AddMinutes(1));
        state = TimerBoard.Lap(TimerBoard.StartStopwatch(state, T0), T0.AddSeconds(3));
        store.Save(state);

        var again = new TimerStore(db).Load();
        again.Timers.Select(t => (t.Id, t.Label, t.EndsAt, t.PausedLeft)).ShouldBe([("a", "Tea", (DateTimeOffset?)T0.AddMinutes(5), (TimeSpan?)null), ("b", "5 min timer", null, TimeSpan.FromMinutes(4))]);
        again.Stopwatch.StartedAt.ShouldBe(T0);
        again.Stopwatch.Laps.ShouldBe([TimeSpan.FromSeconds(3)]);
    }
}
