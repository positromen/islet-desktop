using Islet.Core.Agents;
using Islet.Core.Agents.Usage;

namespace Islet.Core.Tests.Agents;

public sealed class UsageWarningsTests
{
    private static readonly DateTimeOffset Reset = new(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Crossing_seventy_then_ninety_alerts_once_each()
    {
        var warnings = new UsageWarnings();
        Check(warnings, 50).ShouldBeEmpty();
        Check(warnings, 71).Single().Threshold.ShouldBe(70);
        Check(warnings, 80).ShouldBeEmpty();
        Check(warnings, 91).Single().Threshold.ShouldBe(90);
        Check(warnings, 99).ShouldBeEmpty();
    }

    [Fact]
    public void Jumping_past_both_announces_only_ninety()
    {
        var warnings = new UsageWarnings();
        var alert = Check(warnings, 96).Single();
        (alert.Threshold, alert.Label).ShouldBe((90, "Weekly limit"));
        Check(warnings, 72).ShouldBeEmpty();
    }

    [Fact]
    public void A_new_window_re_arms_and_a_wobbling_reset_time_does_not()
    {
        var warnings = new UsageWarnings();
        Check(warnings, 75).Count.ShouldBe(1);

        // The same reset reported a few seconds later is the same window.
        Check(warnings, 76, Reset.AddSeconds(20)).ShouldBeEmpty();

        // After the reset: a fresh window.
        Check(warnings, 10, Reset.AddDays(7)).ShouldBeEmpty();
        Check(warnings, 72, Reset.AddDays(7)).Single().Threshold.ShouldBe(70);
    }

    [Fact]
    public void Marks_survive_a_restart()
    {
        var first = new UsageWarnings();
        Check(first, 92).Count.ShouldBe(1);
        var again = new UsageWarnings(marks: UsageWarnings.Load(first.Save()));
        Check(again, 93).ShouldBeEmpty();
        UsageWarnings.Load("{ broken").ShouldBeEmpty();
        UsageWarnings.Load(null).ShouldBeEmpty();
    }

    [Fact]
    public void Custom_thresholds_and_budgets()
    {
        var warnings = new UsageWarnings([50, 80, 100]);
        warnings.Thresholds.ShouldBe([50, 80, 100]);
        new UsageWarnings([0, 150, 70, 70]).Thresholds.ShouldBe([70]);

        var today = new DateOnly(2026, 11, 5);
        var summary = new UsageSummary(
            UsageTotals.Empty with { Cost = 15m },
            UsageTotals.Empty with { Cost = 80m },
            [], [], []);
        var meters = UsageWarnings.BudgetMeters(summary, dailyBudget: 20m, weeklyBudget: 100m, today).ToList();
        meters.Select(m => (m.Id, m.Percent)).ShouldBe([("budget.day", 75d), ("budget.week", 80d)]);
        UsageWarnings.BudgetMeters(summary, 0, 0, today).ShouldBeEmpty();

        var alerts = new UsageWarnings().Check(meters);
        alerts.Select(a => (a.MeterId, a.Threshold)).ShouldBe([("budget.day", 70), ("budget.week", 70)]);
    }

    [Fact]
    public void Account_meters_come_from_the_limit_windows()
    {
        var meters = UsageWarnings.AccountMeters(new UsageWindow(50, Reset), new UsageWindow(96, Reset.AddDays(1))).ToList();
        meters.Select(m => m.Label).ShouldBe(["5-hour limit", "Weekly limit"]);
        UsageWarnings.AccountMeters(null, null).ShouldBeEmpty();
    }

    private static List<UsageAlert> Check(UsageWarnings warnings, double percent, DateTimeOffset? resets = null) =>
        warnings.Check(UsageWarnings.AccountMeters(null, new UsageWindow(percent, resets ?? Reset)));
}
