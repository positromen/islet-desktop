using Ical.Net;
using Ical.Net.DataTypes;
using IcalCalendar = Ical.Net.Calendar;
using IcalEvent = Ical.Net.CalendarComponents.CalendarEvent;

namespace Islet.Core.Calendar;

/// <summary>
/// One occurrence on the agenda. All-day items start at local midnight and end at the next
/// day's midnight (or later for multi-day ones). <see cref="FeedId"/> null = a local event.
/// </summary>
public sealed record AgendaItem(
    string? FeedId,
    string Uid,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool AllDay,
    string? Location = null,
    JoinLink? Join = null)
{
    public bool IsOn(DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var dayStart = Midnight(day, zone);
        return Start < Midnight(day.AddDays(1), zone) && End > dayStart;
    }

    public static DateTimeOffset Midnight(DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}

/// <summary>
/// CAL-02: reads an ICS feed into agenda items for a time range. Ical.Net expands recurrences
/// (RRULE, EXDATE, RECURRENCE-ID overrides); cancelled events are dropped; floating times are
/// read as the PC's local time.
/// </summary>
public static class IcsReader
{
    /// <summary>A runaway rule (every minute, no end) stops here rather than eating memory.</summary>
    public const int MaxOccurrences = 2000;

    /// <exception cref="FormatException">The text isn't a calendar.</exception>
    public static IReadOnlyList<AgendaItem> Read(string ics, string? feedId, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        IcalCalendar? calendar;
        try
        {
            calendar = IcalCalendar.Load(ics);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FormatException("Not an iCalendar feed.", ex);
        }

        if (calendar is null)
        {
            throw new FormatException("Not an iCalendar feed.");
        }

        // Start a day early so an event already under way at `from` is included.
        var start = new CalDateTime(from.UtcDateTime.AddDays(-1), "UTC");
        var end = new CalDateTime(to.UtcDateTime, "UTC");
        var items = new List<AgendaItem>();
        foreach (var occurrence in calendar.GetOccurrences(start).TakeWhileBefore(end).Take(MaxOccurrences))
        {
            if (occurrence.Source is not IcalEvent e || string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var allDay = !occurrence.Period.StartTime.HasTime;
            var itemStart = ToOffset(occurrence.Period.StartTime, zone);
            var itemEnd = occurrence.Period.EffectiveEndTime is { } effective ? ToOffset(effective, zone) : itemStart.AddDays(allDay ? 1 : 0);
            if (itemEnd <= itemStart)
            {
                itemEnd = allDay ? itemStart.AddDays(1) : itemStart;
            }

            // The early start above can bring in items that ended before the range.
            if (itemEnd <= from && itemStart < from)
            {
                continue;
            }

            var title = string.IsNullOrWhiteSpace(e.Summary) ? "Busy" : e.Summary.Trim();
            items.Add(new AgendaItem(feedId, e.Uid ?? title, title, itemStart, itemEnd, allDay, Clean(e.Location), JoinLinks.Find(e.Url?.ToString(), e.Location, e.Description)));
        }

        return [.. items.OrderBy(i => i.Start).ThenBy(i => i.Title, StringComparer.CurrentCulture)];
    }

    private static DateTimeOffset ToOffset(CalDateTime value, TimeZoneInfo zone)
    {
        if (!value.HasTime)
        {
            return AgendaItem.Midnight(DateOnly.FromDateTime(value.Value), zone);
        }

        if (value.TzId is null)
        {
            // Floating time: the wall clock wherever the reader is.
            var local = DateTime.SpecifyKind(value.Value, DateTimeKind.Unspecified);
            return new DateTimeOffset(local, zone.GetUtcOffset(local));
        }

        return TimeZoneInfo.ConvertTime(new DateTimeOffset(value.AsUtc, TimeSpan.Zero), zone);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
