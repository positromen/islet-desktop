using Islet.Core.Calendar;

namespace Islet.Core.Tests.Calendar;

public sealed class CalendarViewsTests
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly TimeSpan Lead = TimeSpan.FromMinutes(30);
    private static readonly DateTimeOffset Ten = new(2026, 11, 4, 10, 0, 0, TimeSpan.FromHours(5.5));

    private static AgendaItem Event(string title, DateTimeOffset start, int minutes = 30, bool allDay = false, string? feed = "f") =>
        new(feed, title, title, start, start.AddMinutes(minutes), allDay);

    [Fact]
    public void The_countdown_appears_exactly_thirty_minutes_before()
    {
        AgendaItem[] items = [Event("Standup", Ten)];
        Countdown.For(items, Ten.AddMinutes(-30).AddSeconds(-1), Lead).ShouldBeNull();
        Countdown.For(items, Ten.AddMinutes(-30), Lead)!.Text.ShouldBe("Standup in 30 min");
        Countdown.For(items, Ten.AddMinutes(-11.5), Lead)!.Text.ShouldBe("Standup in 12 min");
        Countdown.For(items, Ten.AddSeconds(-10), Lead)!.Text.ShouldBe("Standup in 1 min");
    }

    [Fact]
    public void It_says_now_for_two_minutes_then_goes()
    {
        AgendaItem[] items = [Event("Standup", Ten)];
        Countdown.For(items, Ten, Lead)!.Text.ShouldBe("Standup now");
        Countdown.For(items, Ten.AddMinutes(1.9), Lead)!.MinutesLeft.ShouldBe(0);
        Countdown.For(items, Ten.AddMinutes(2), Lead).ShouldBeNull();
    }

    [Fact]
    public void The_soonest_timed_event_wins_and_all_day_ones_never_count_down()
    {
        AgendaItem[] items = [Event("Holiday", Ten.AddHours(-10), 1440, allDay: true), Event("Later", Ten.AddMinutes(20)), Event("Sooner", Ten.AddMinutes(5))];
        Countdown.For(items, Ten, Lead)!.Event.Title.ShouldBe("Sooner");
    }

    [Fact]
    public void The_next_change_is_the_next_minute_tick_or_the_next_start()
    {
        AgendaItem[] items = [Event("Standup", Ten)];
        Countdown.NextChange(items, Ten.AddHours(-2), Lead).ShouldBe(Ten.AddMinutes(-30));
        Countdown.NextChange(items, Ten.AddMinutes(-11.5), Lead).ShouldBe(Ten.AddMinutes(-11));
        Countdown.NextChange(items, Ten.AddSeconds(30), Lead).ShouldBe(Ten.AddMinutes(2));
        Countdown.NextChange([], Ten, Lead).ShouldBeNull();
    }

    [Fact]
    public void November_2026_starts_on_a_sunday_in_a_monday_first_grid()
    {
        var days = MonthGrid.Days(2026, 11, DayOfWeek.Monday);
        days.Count.ShouldBe(42);
        days[0].ShouldBe(new DateOnly(2026, 10, 26));
        days[6].ShouldBe(new DateOnly(2026, 11, 1));
        days.ShouldContain(new DateOnly(2026, 11, 30));
    }

    [Fact]
    public void Dots_are_one_per_feed_up_to_three()
    {
        var day = new DateOnly(2026, 11, 4);
        AgendaItem[] items = [Event("a", Ten, feed: "work"), Event("b", Ten.AddHours(1), feed: "work"), Event("c", Ten.AddHours(2), feed: null), Event("d", Ten.AddHours(3), feed: "home"), Event("e", Ten.AddHours(4), feed: "gym")];
        MonthGrid.Dots(day, items, India).ShouldBe(["work", null, "home"]);
        MonthGrid.Dots(day.AddDays(1), items, India).ShouldBeEmpty();
    }

    [Fact]
    public void A_days_list_puts_all_day_items_first()
    {
        var day = new DateOnly(2026, 11, 4);
        AgendaItem[] items = [Event("Call", Ten), Event("Holiday", AgendaItem.Midnight(day, India), 1440, allDay: true)];
        MonthGrid.On(day, items, India).Select(i => i.Title).ShouldBe(["Holiday", "Call"]);
    }
}
