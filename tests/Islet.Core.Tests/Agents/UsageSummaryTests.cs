using Islet.Core.Agents.Usage;

namespace Islet.Core.Tests.Agents;

public sealed class UsageSummaryTests
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "IST", "IST");

    // 2026-11-05 12:00 in India.
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 6, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Today_week_days_models_and_projects_follow_the_local_day()
    {
        UsageReply[] replies =
        [
            Reply("a", Now.AddHours(-1), "claude-opus-5-5", "islet", output: 1_000_000), // today: $20
            Reply("b", new DateTimeOffset(2026, 11, 4, 19, 0, 0, TimeSpan.Zero), "claude-opus-5-5", "islet", output: 500_000), // 00:30 on the 5th in India: today, $10
            Reply("c", new DateTimeOffset(2026, 11, 4, 18, 0, 0, TimeSpan.Zero), "claude-sonnet-5-5", "site", output: 1_000_000), // 23:30 on the 4th: yesterday, $10
            Reply("d", Now.AddDays(-6), "claude-opus-5-5", "islet", input: 1_000_000), // 6 days ago: in the week, $4
            Reply("e", Now.AddDays(-7), "claude-opus-5-5", "islet", input: 1_000_000), // 7 days ago: outside the week, inside 30 days
            Reply("f", Now.AddDays(-40), "claude-opus-5-5", "islet", input: 1_000_000), // outside everything
            Reply("g", Now.AddMinutes(-5), "mystery-model", "islet", output: 1000), // today, no price
        ];

        var summary = UsageSummary.Build(replies, PriceTable.Embedded, Now, India);
        summary.Today.Cost.ShouldBe(30m);
        summary.Today.Tokens.ShouldBe(1_501_000);
        summary.Today.Unpriced.ShouldBe(1000);
        summary.Week.Cost.ShouldBe(44m);
        summary.Days.Count.ShouldBe(30);
        summary.Days[^1].Day.ShouldBe(new DateOnly(2026, 11, 5));
        summary.Days[^2].Totals.Cost.ShouldBe(10m);
        summary.Days.Sum(d => d.Totals.Cost).ShouldBe(48m);
        summary.ByModel[0].Model.ShouldBe("claude-opus-5-5");
        summary.ByModel[0].Totals.Cost.ShouldBe(38m);
        summary.ByProject.Select(p => p.Project).ShouldBe(["islet", "site"]);
    }

    [Fact]
    public void No_replies_gives_zeros_for_every_day()
    {
        var summary = UsageSummary.Build([], PriceTable.Embedded, Now, India, days: 7);
        summary.Today.ShouldBe(UsageTotals.Empty);
        summary.Days.Count.ShouldBe(7);
        summary.Days.ShouldAllBe(d => d.Totals.Tokens == 0);
        summary.ByModel.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(950, "950")]
    [InlineData(12_345, "12.3K")]
    [InlineData(48_200_000, "48.2M")]
    [InlineData(1_250_000_000, "1.25B")]
    public void Token_counts_read_short(long n, string expected) =>
        UsageSummary.Tokens(n).Replace(',', '.').ShouldBe(expected);

    [Fact]
    public void Money_reads_in_dollars() =>
        (UsageSummary.Money(31.4m), UsageSummary.Money(0.042m), UsageSummary.Money(1240.6m)).ShouldBe(("$31.40", "$0.04", "$1,241"));

    private static UsageReply Reply(string key, DateTimeOffset at, string model, string project, long input = 0, long output = 0) =>
        new(key, at, model, project, input, output, 0, 0, 0);
}
