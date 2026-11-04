namespace Islet.Core.Calendar;

/// <summary>What the countdown beside the pill says: "Standup in 12 min", or "Standup now".</summary>
public sealed record CountdownItem(AgendaItem Event, string Text, int MinutesLeft);

/// <summary>
/// CAL-01: the countdown beside the pill. It starts <c>lead</c> before the next timed event, counts
/// whole minutes (rounded up, so it never says "in 0 min") and says "now" for two minutes after
/// the start. All-day events never count down.
/// </summary>
public static class Countdown
{
    public static readonly TimeSpan NowFor = TimeSpan.FromMinutes(2);

    public static CountdownItem? For(IEnumerable<AgendaItem> items, DateTimeOffset now, TimeSpan lead)
    {
        ArgumentNullException.ThrowIfNull(items);
        var next = items
            .Where(i => !i.AllDay && i.Start > now - NowFor && i.Start - now <= lead)
            .OrderBy(i => i.Start)
            .FirstOrDefault();
        if (next is null)
        {
            return null;
        }

        var left = next.Start - now;
        if (left <= TimeSpan.Zero)
        {
            return new CountdownItem(next, $"{next.Title} now", 0);
        }

        var minutes = (int)Math.Ceiling(left.TotalMinutes);
        return new CountdownItem(next, $"{next.Title} in {minutes} min", minutes);
    }

    /// <summary>When the countdown next changes: its next minute while showing, else when the next one starts.</summary>
    public static DateTimeOffset? NextChange(IEnumerable<AgendaItem> items, DateTimeOffset now, TimeSpan lead)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (For(items, now, lead) is { } showing)
        {
            var left = showing.Event.Start - now;
            if (left <= TimeSpan.Zero)
            {
                return showing.Event.Start + NowFor;
            }

            // The text changes as the minutes left tick over (ceiling), i.e. at Start - whole minutes.
            var wholeMinutesLater = left - TimeSpan.FromMinutes(Math.Ceiling(left.TotalMinutes) - 1);
            return now + wholeMinutesLater;
        }

        return items
            .Where(i => !i.AllDay && i.Start - lead > now)
            .Select(i => (DateTimeOffset?)(i.Start - lead))
            .Min();
    }
}

/// <summary>CAL-03: the mini month's six weeks of days and each day's event dots.</summary>
public static class MonthGrid
{
    public const int MaxDots = 3;

    /// <summary>42 days: the weeks that hold <paramref name="month"/>, starting on <paramref name="firstDay"/>.</summary>
    public static IReadOnlyList<DateOnly> Days(int year, int month, DayOfWeek firstDay)
    {
        var first = new DateOnly(year, month, 1);
        var lead = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        var start = first.AddDays(-lead);
        return [.. Enumerable.Range(0, 42).Select(start.AddDays)];
    }

    /// <summary>Up to three dots for a day, one per feed in agenda order (null = a local event).</summary>
    public static IReadOnlyList<string?> Dots(DateOnly day, IEnumerable<AgendaItem> items, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Where(i => i.IsOn(day, zone)).Select(i => i.FeedId).Distinct().Take(MaxDots)];
    }

    /// <summary>A day's items: all-day ones first, then by start.</summary>
    public static IReadOnlyList<AgendaItem> On(DateOnly day, IEnumerable<AgendaItem> items, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Where(i => i.IsOn(day, zone)).OrderByDescending(i => i.AllDay).ThenBy(i => i.Start)];
    }
}
