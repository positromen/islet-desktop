using Islet.Core.Calendar;

namespace Islet.Core.Tests.Calendar;

public sealed class IcsReaderTests
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly DateTimeOffset Monday = new(2026, 11, 2, 0, 0, 0, TimeSpan.FromHours(5.5));

    private static string Ics(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Islet tests//EN\r\n" + string.Join("\r\n", events) + "\r\nEND:VCALENDAR\r\n";

    private static IReadOnlyList<AgendaItem> Week(string ics) => IcsReader.Read(ics, "feed", Monday, Monday.AddDays(7), India);

    [Fact]
    public void A_weekly_meeting_in_a_named_zone_lands_at_local_times()
    {
        var items = Week(Ics("""
            BEGIN:VEVENT
            UID:standup
            SUMMARY:Standup
            DTSTART;TZID=Asia/Kolkata:20261020T100000
            DTEND;TZID=Asia/Kolkata:20261020T101500
            RRULE:FREQ=WEEKLY;BYDAY=TU,TH
            END:VEVENT
            """));
        items.Select(i => i.Start).ShouldBe([new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.FromHours(5.5)), new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.FromHours(5.5))]);
        items[0].End.ShouldBe(items[0].Start.AddMinutes(15));
        items[0].Title.ShouldBe("Standup");
        items[0].AllDay.ShouldBeFalse();
    }

    [Fact]
    public void Outlook_style_windows_zone_names_work()
    {
        var items = Week(Ics("""
            BEGIN:VTIMEZONE
            TZID:India Standard Time
            BEGIN:STANDARD
            DTSTART:16010101T000000
            TZOFFSETFROM:+0530
            TZOFFSETTO:+0530
            END:STANDARD
            END:VTIMEZONE
            BEGIN:VEVENT
            UID:review
            SUMMARY:Review
            DTSTART;TZID=India Standard Time:20261104T153000
            DTEND;TZID=India Standard Time:20261104T163000
            END:VEVENT
            """));
        items.Single().Start.ShouldBe(new DateTimeOffset(2026, 11, 4, 15, 30, 0, TimeSpan.FromHours(5.5)));
    }

    [Fact]
    public void Utc_times_are_converted_to_local()
    {
        var item = Week(Ics("""
            BEGIN:VEVENT
            UID:call
            SUMMARY:Call
            DTSTART:20261104T090000Z
            DTEND:20261104T093000Z
            END:VEVENT
            """)).Single();
        item.Start.ShouldBe(new DateTimeOffset(2026, 11, 4, 14, 30, 0, TimeSpan.FromHours(5.5)));
        item.Start.Offset.ShouldBe(TimeSpan.FromHours(5.5));
    }

    [Fact]
    public void Excluded_dates_and_moved_occurrences_are_respected()
    {
        var items = Week(Ics("""
            BEGIN:VEVENT
            UID:daily
            SUMMARY:Daily sync
            DTSTART;TZID=Asia/Kolkata:20261102T090000
            DTEND;TZID=Asia/Kolkata:20261102T091500
            RRULE:FREQ=DAILY;COUNT=5
            EXDATE;TZID=Asia/Kolkata:20261103T090000
            END:VEVENT
            BEGIN:VEVENT
            UID:daily
            RECURRENCE-ID;TZID=Asia/Kolkata:20261104T090000
            SUMMARY:Daily sync (moved)
            DTSTART;TZID=Asia/Kolkata:20261104T113000
            DTEND;TZID=Asia/Kolkata:20261104T114500
            END:VEVENT
            """));
        items.Select(i => (i.Start.Day, i.Start.Hour)).ShouldBe([(2, 9), (4, 11), (5, 9), (6, 9)]);
        items[1].Title.ShouldBe("Daily sync (moved)");
    }

    [Fact]
    public void All_day_events_cover_their_local_day()
    {
        var item = Week(Ics("""
            BEGIN:VEVENT
            UID:holiday
            SUMMARY:Diwali
            DTSTART;VALUE=DATE:20261108
            DTEND;VALUE=DATE:20261109
            END:VEVENT
            """)).Single();
        item.AllDay.ShouldBeTrue();
        item.Start.ShouldBe(new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.FromHours(5.5)));
        item.End.ShouldBe(item.Start.AddDays(1));
        item.IsOn(new DateOnly(2026, 11, 8), India).ShouldBeTrue();
        item.IsOn(new DateOnly(2026, 11, 9), India).ShouldBeFalse();
    }

    [Fact]
    public void Cancelled_events_are_dropped_and_untitled_ones_read_busy()
    {
        var items = Week(Ics("""
            BEGIN:VEVENT
            UID:gone
            SUMMARY:Cancelled thing
            STATUS:CANCELLED
            DTSTART:20261104T090000Z
            DTEND:20261104T100000Z
            END:VEVENT
            BEGIN:VEVENT
            UID:private
            DTSTART:20261104T110000Z
            DTEND:20261104T120000Z
            END:VEVENT
            """));
        items.Single().Title.ShouldBe("Busy");
    }

    [Fact]
    public void Floating_times_are_the_readers_wall_clock()
    {
        var item = Week(Ics("""
            BEGIN:VEVENT
            UID:gym
            SUMMARY:Gym
            DTSTART:20261104T180000
            DTEND:20261104T190000
            END:VEVENT
            """)).Single();
        item.Start.ShouldBe(new DateTimeOffset(2026, 11, 4, 18, 0, 0, TimeSpan.FromHours(5.5)));
    }

    [Fact]
    public void An_event_already_under_way_is_included_and_finished_ones_are_not()
    {
        var from = new DateTimeOffset(2026, 11, 4, 10, 30, 0, TimeSpan.FromHours(5.5));
        var items = IcsReader.Read(Ics("""
            BEGIN:VEVENT
            UID:workshop
            SUMMARY:Workshop
            DTSTART;TZID=Asia/Kolkata:20261104T100000
            DTEND;TZID=Asia/Kolkata:20261104T120000
            END:VEVENT
            BEGIN:VEVENT
            UID:breakfast
            SUMMARY:Breakfast
            DTSTART;TZID=Asia/Kolkata:20261104T080000
            DTEND;TZID=Asia/Kolkata:20261104T090000
            END:VEVENT
            """), "feed", from, from.AddHours(6), India);
        items.Single().Title.ShouldBe("Workshop");
    }

    [Fact]
    public void A_never_ending_rule_stops_at_the_range_end()
    {
        var items = Week(Ics("""
            BEGIN:VEVENT
            UID:forever
            SUMMARY:Ping
            DTSTART:20200101T000000Z
            DTEND:20200101T000500Z
            RRULE:FREQ=HOURLY
            END:VEVENT
            """));
        items.Count.ShouldBe(7 * 24);
    }

    [Fact]
    public void Join_links_are_found_in_the_location_or_description()
    {
        var item = Week(Ics("""
            BEGIN:VEVENT
            UID:meet
            SUMMARY:Design review
            DTSTART:20261104T090000Z
            DTEND:20261104T100000Z
            DESCRIPTION:Join with Google Meet: https://meet.google.com/abc-defg-hij\nOr dial in
            END:VEVENT
            """)).Single();
        item.Join!.Service.ShouldBe("Google Meet");
        item.Join.Url.ToString().ShouldBe("https://meet.google.com/abc-defg-hij");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Not found</html>")]
    public void Text_that_isnt_a_calendar_is_a_format_error(string text) =>
        Should.Throw<FormatException>(() => IcsReader.Read(text, "feed", Monday, Monday.AddDays(1), India));
}
