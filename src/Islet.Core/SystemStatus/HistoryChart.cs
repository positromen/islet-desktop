namespace Islet.Core.SystemStatus;

/// <summary>A point in chart space: x from the left edge, y from the top.</summary>
public readonly record struct ChartPoint(double X, double Y);

/// <summary>Average and peak of one series over the shown range (null with no data).</summary>
public sealed record SeriesStats(double Average, double Peak);

/// <summary>
/// SYS-15: turns per-minute history into polyline segments for the dashboard. A gap of more than
/// two minutes (Islet wasn't running, or the PC slept) breaks the line instead of drawing a ramp.
/// </summary>
public static class HistoryChart
{
    public static readonly TimeSpan Gap = TimeSpan.FromMinutes(2);

    public static IReadOnlyList<IReadOnlyList<ChartPoint>> Segments(
        IReadOnlyList<MinuteRow> rows, Func<MinuteRow, double?> value, DateTimeOffset from, DateTimeOffset to, double width, double height, double max)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(value);
        var span = (to - from).TotalSeconds;
        if (span <= 0 || width <= 0 || height <= 0 || max <= 0)
        {
            return [];
        }

        var segments = new List<IReadOnlyList<ChartPoint>>();
        var current = new List<ChartPoint>();
        DateTimeOffset? previous = null;
        foreach (var row in rows)
        {
            if (row.Minute < from || row.Minute > to || value(row) is not { } v)
            {
                continue;
            }

            if (previous is { } p && row.Minute - p > Gap && current.Count > 0)
            {
                segments.Add(current);
                current = [];
            }

            var x = width * (row.Minute - from).TotalSeconds / span;
            var y = height - (height * Math.Clamp(v, 0, max) / max);
            current.Add(new ChartPoint(x, y));
            previous = row.Minute;
        }

        if (current.Count > 0)
        {
            segments.Add(current);
        }

        return segments;
    }

    public static SeriesStats? Stats(IEnumerable<MinuteRow> rows, Func<MinuteRow, double?> value)
    {
        var values = rows.Select(value).OfType<double>().ToList();
        return values.Count == 0 ? null : new SeriesStats(values.Average(), values.Max());
    }

    /// <summary>A round axis maximum for rates: the next 1, 2 or 5 step at or above the peak (1 KB/s at least).</summary>
    public static double NiceMax(double peak)
    {
        var floor = Math.Max(peak, 1024);
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(floor)));
        foreach (var step in new[] { 1, 2, 5, 10 })
        {
            if (step * magnitude >= floor)
            {
                return step * magnitude;
            }
        }

        return 10 * magnitude;
    }
}
