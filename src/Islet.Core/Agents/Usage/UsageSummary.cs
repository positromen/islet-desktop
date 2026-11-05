using System.Globalization;

namespace Islet.Core.Agents.Usage;

/// <summary>Tokens and API-equivalent cost for a span; <see cref="Unpriced"/> counts tokens from models with no price.</summary>
public sealed record UsageTotals(long Tokens, long Input, long Output, long CacheWrite, long CacheRead, decimal Cost, long Unpriced, int Replies)
{
    public static UsageTotals Empty { get; } = new(0, 0, 0, 0, 0, 0, 0, 0);

    public UsageTotals Add(UsageReply reply, decimal? cost) => new(
        Tokens + reply.Total,
        Input + reply.Input,
        Output + reply.Output,
        CacheWrite + reply.CacheWrite5m + reply.CacheWrite1h,
        CacheRead + reply.CacheRead,
        Cost + (cost ?? 0),
        Unpriced + (cost is null ? reply.Total : 0),
        Replies + 1);
}

/// <summary>One local day's totals.</summary>
public sealed record UsageDay(DateOnly Day, UsageTotals Totals);

/// <summary>
/// AGT-20/21, ANL-01/07/08/09: today, the last seven days, each of the last <c>days</c> local days,
/// and the split by model and by project over that range. Days follow the owner's time zone.
/// </summary>
public sealed record UsageSummary(UsageTotals Today, UsageTotals Week, IReadOnlyList<UsageDay> Days, IReadOnlyList<(string Model, UsageTotals Totals)> ByModel, IReadOnlyList<(string Project, UsageTotals Totals)> ByProject)
{
    /// <summary>The split by model over the last seven days only.</summary>
    public IReadOnlyList<(string Model, UsageTotals Totals)> WeekByModel { get; init; } = [];

    /// <summary>The split by project over the last seven days only.</summary>
    public IReadOnlyList<(string Project, UsageTotals Totals)> WeekByProject { get; init; } = [];

    public static UsageSummary Build(IEnumerable<UsageReply> replies, PriceTable prices, DateTimeOffset now, TimeZoneInfo zone, int days = 30)
    {
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(prices);
        ArgumentNullException.ThrowIfNull(zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date);
        var first = today.AddDays(-(days - 1));
        var weekStart = today.AddDays(-6);
        var byDay = new Dictionary<DateOnly, UsageTotals>();
        var byModel = new Dictionary<string, UsageTotals>(StringComparer.Ordinal);
        var byProject = new Dictionary<string, UsageTotals>(StringComparer.OrdinalIgnoreCase);
        var weekByModel = new Dictionary<string, UsageTotals>(StringComparer.Ordinal);
        var weekByProject = new Dictionary<string, UsageTotals>(StringComparer.OrdinalIgnoreCase);
        var todayTotals = UsageTotals.Empty;
        var week = UsageTotals.Empty;
        foreach (var reply in replies)
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(reply.At, zone).Date);
            if (day < first || day > today)
            {
                continue;
            }

            var cost = prices.Cost(reply);
            byDay[day] = byDay.GetValueOrDefault(day, UsageTotals.Empty).Add(reply, cost);
            byModel[reply.Model] = byModel.GetValueOrDefault(reply.Model, UsageTotals.Empty).Add(reply, cost);
            byProject[reply.Project] = byProject.GetValueOrDefault(reply.Project, UsageTotals.Empty).Add(reply, cost);
            if (day >= weekStart)
            {
                week = week.Add(reply, cost);
                weekByModel[reply.Model] = weekByModel.GetValueOrDefault(reply.Model, UsageTotals.Empty).Add(reply, cost);
                weekByProject[reply.Project] = weekByProject.GetValueOrDefault(reply.Project, UsageTotals.Empty).Add(reply, cost);
            }

            if (day == today)
            {
                todayTotals = todayTotals.Add(reply, cost);
            }
        }

        return new UsageSummary(
            todayTotals,
            week,
            [.. Enumerable.Range(0, days).Select(i => first.AddDays(i)).Select(d => new UsageDay(d, byDay.GetValueOrDefault(d, UsageTotals.Empty)))],
            Ranked(byModel),
            Ranked(byProject))
        {
            WeekByModel = Ranked(weekByModel),
            WeekByProject = Ranked(weekByProject),
        };
    }

    // Most costly first; tokens break ties (and order unpriced models).
    private static List<(string, UsageTotals)> Ranked(Dictionary<string, UsageTotals> totals) =>
        [.. totals.OrderByDescending(t => t.Value.Cost).ThenByDescending(t => t.Value.Tokens).Select(t => (t.Key, t.Value))];

    /// <summary>"48.2M", "512K", "900".</summary>
    public static string Tokens(long n) => n switch
    {
        >= 1_000_000_000 => string.Create(CultureInfo.CurrentCulture, $"{n / 1_000_000_000.0:0.##}B"),
        >= 1_000_000 => string.Create(CultureInfo.CurrentCulture, $"{n / 1_000_000.0:0.#}M"),
        >= 1_000 => string.Create(CultureInfo.CurrentCulture, $"{n / 1_000.0:0.#}K"),
        _ => n.ToString(CultureInfo.CurrentCulture),
    };

    /// <summary>"$31.40", "$0.42", "$1,240".</summary>
    public static string Money(decimal usd) => usd >= 1000
        ? string.Create(CultureInfo.InvariantCulture, $"${usd:#,0}")
        : string.Create(CultureInfo.InvariantCulture, $"${usd:0.00}");
}
