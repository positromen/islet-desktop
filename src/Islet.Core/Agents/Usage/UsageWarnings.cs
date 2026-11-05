using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.Agents.Usage;

/// <summary>One thing that can run out: its share used and the window it belongs to (a new window re-arms its warnings).</summary>
public sealed record UsageMeter(string Id, string Label, double Percent, string Window, DateTimeOffset? Resets);

/// <summary>A threshold crossed for the first time in a window.</summary>
public sealed record UsageAlert(string MeterId, string Label, int Threshold, double Percent, DateTimeOffset? Resets);

/// <summary>The highest threshold already announced for a meter in its window.</summary>
public sealed record WarningMark(string Window, int Announced);

/// <summary>
/// AGT-24: warns once when a meter crosses each threshold (default 70% and 90%) within its window.
/// Jumping straight past several announces only the highest; staying above repeats nothing; a new
/// window (the limit reset, or the next day or week) re-arms. Marks survive restarts.
/// </summary>
public sealed class UsageWarnings
{
    public static readonly int[] DefaultThresholds = [70, 90];

    private readonly Dictionary<string, WarningMark> _marks;

    public UsageWarnings(IReadOnlyList<int>? thresholds = null, IDictionary<string, WarningMark>? marks = null)
    {
        Thresholds = [.. (thresholds is { Count: > 0 } ? thresholds : DefaultThresholds).Where(t => t is > 0 and <= 100).Distinct().Order()];
        _marks = new Dictionary<string, WarningMark>(marks ?? new Dictionary<string, WarningMark>(), StringComparer.Ordinal);
    }

    public IReadOnlyList<int> Thresholds { get; }

    public IReadOnlyDictionary<string, WarningMark> Marks => _marks;

    public List<UsageAlert> Check(IEnumerable<UsageMeter> meters)
    {
        ArgumentNullException.ThrowIfNull(meters);
        var alerts = new List<UsageAlert>();
        foreach (var meter in meters)
        {
            var mark = _marks.GetValueOrDefault(meter.Id);
            var announced = mark is not null && mark.Window == meter.Window ? mark.Announced : 0;
            var crossed = Thresholds.Where(t => meter.Percent >= t).DefaultIfEmpty(0).Max();
            if (crossed > announced)
            {
                alerts.Add(new UsageAlert(meter.Id, meter.Label, crossed, meter.Percent, meter.Resets));
                announced = crossed;
            }

            _marks[meter.Id] = new WarningMark(meter.Window, announced);
        }

        return alerts;
    }

    /// <summary>The Claude account's own limits (the usage ring's numbers), keyed by when each resets.</summary>
    public static IEnumerable<UsageMeter> AccountMeters(UsageWindow? fiveHour, UsageWindow? sevenDay)
    {
        if (fiveHour is not null)
        {
            yield return new UsageMeter("account.5h", "5-hour limit", fiveHour.UsedPercent, WindowOf(fiveHour.ResetsAt), fiveHour.ResetsAt);
        }

        if (sevenDay is not null)
        {
            yield return new UsageMeter("account.7d", "Weekly limit", sevenDay.UsedPercent, WindowOf(sevenDay.ResetsAt), sevenDay.ResetsAt);
        }
    }

    /// <summary>The owner's API-equivalent budgets: per local day and per rolling 7 days (keyed by the week's last day).</summary>
    public static IEnumerable<UsageMeter> BudgetMeters(UsageSummary summary, decimal dailyBudget, decimal weeklyBudget, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (dailyBudget > 0)
        {
            yield return new UsageMeter("budget.day", "Daily budget", (double)(summary.Today.Cost / dailyBudget * 100), today.ToString("O", CultureInfo.InvariantCulture), null);
        }

        if (weeklyBudget > 0)
        {
            yield return new UsageMeter("budget.week", "Weekly budget", (double)(summary.Week.Cost / weeklyBudget * 100), $"w{today.DayNumber / 7}", null);
        }
    }

    public string Save() => JsonSerializer.Serialize(_marks, UsageWarningsJsonContext.Default.DictionaryStringWarningMark);

    public static Dictionary<string, WarningMark> Load(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(json, UsageWarningsJsonContext.Default.DictionaryStringWarningMark) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    // A reset time can wobble by seconds between polls: the window is its reset to the minute.
    private static string WindowOf(DateTimeOffset? resets) =>
        resets is { } r ? r.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture) : "unknown";
}

[JsonSerializable(typeof(Dictionary<string, WarningMark>))]
public sealed partial class UsageWarningsJsonContext : JsonSerializerContext;
