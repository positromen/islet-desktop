using System.Text.Json;
using Islet.Core.Agents;

namespace Islet.Core.Tests.Agents;

public sealed class ClaudeUsageTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    // The status line example from code.claude.com/docs/en/statusline, trimmed.
    private const string StatusLine = """
        {
          "session_id": "abc123", "transcript_path": "C:/Users/me/.claude/projects/x/abc123.jsonl",
          "workspace": { "current_dir": "C:/code/secret-project" },
          "model": { "id": "claude-opus-5-5", "display_name": "Opus" },
          "context_window": { "total_input_tokens": 15500, "total_output_tokens": 1200, "context_window_size": 200000, "used_percentage": 8 },
          "rate_limits": {
            "five_hour": { "used_percentage": 23.5, "resets_at": 1800008040 },
            "seven_day": { "used_percentage": 41.2, "resets_at": 1800280000 }
          }
        }
        """;

    [Fact]
    public void Reads_the_limits_and_context_from_a_status_line()
    {
        var usage = ClaudeUsage.FromStatusLine(StatusLine, Now)!;
        usage.FiveHour.ShouldBe(new UsageWindow(23.5, DateTimeOffset.FromUnixTimeSeconds(1_800_008_040)));
        usage.SevenDay!.UsedPercent.ShouldBe(41.2);
        (usage.ContextTokens, usage.ContextSize, usage.ContextPercent, usage.Model).ShouldBe((15500L, 200000L, 8.0, "Opus"));
    }

    [Fact]
    public void Only_numbers_cross_the_pipe()
    {
        var wire = JsonSerializer.Serialize(ClaudeUsage.FromStatusLine(StatusLine, Now)!, ClaudeUsageJsonContext.Default.ClaudeUsage);
        wire.ShouldNotContain("secret-project");
        wire.ShouldNotContain("abc123");
        wire.ShouldNotContain("transcript");
        JsonSerializer.Deserialize(wire, ClaudeUsageJsonContext.Default.ClaudeUsage)!.FiveHour!.UsedPercent.ShouldBe(23.5);
    }

    [Fact]
    public void Plans_without_limits_still_report_context_and_nothing_useful_is_null()
    {
        var api = ClaudeUsage.FromStatusLine("""{ "context_window": { "total_input_tokens": 900 } }""", Now)!;
        (api.FiveHour, api.ContextTokens).ShouldBe((null, 900L));
        ClaudeUsage.Summary(api, Now).ShouldBe((null, null));
        ClaudeUsage.FromStatusLine("""{ "model": { "display_name": "Opus" } }""", Now).ShouldBeNull();
        ClaudeUsage.FromStatusLine("not json", Now).ShouldBeNull();
    }

    [Fact]
    public void The_ring_shows_the_five_hour_limit_with_every_number_in_the_tooltip()
    {
        var (used, tooltip) = ClaudeUsage.Summary(ClaudeUsage.FromStatusLine(StatusLine, Now), Now);
        used.ShouldBe(23.5);
        tooltip.ShouldBe(string.Join(Environment.NewLine, "5-hour limit: 24% used · resets in 2h 14m", "Weekly limit: 41% used · resets in 3d 5h", "Context: 15.5k of 200k tokens"));
    }

    [Fact]
    public void A_window_past_its_reset_drops_and_the_ring_falls_back_to_the_weekly_one()
    {
        var later = DateTimeOffset.FromUnixTimeSeconds(1_800_010_000);
        var usage = ClaudeUsage.FromStatusLine(StatusLine, Now)!.Current(later);
        usage.FiveHour.ShouldBeNull();
        usage.Ring!.UsedPercent.ShouldBe(41.2);
    }

    [Fact]
    public void Reads_the_account_usage_the_Account_and_Usage_panel_shows()
    {
        const string json = """
            {"five_hour":{"utilization":33.0,"resets_at":"2026-11-04T12:30:00.177519+00:00","limit_dollars":null},
             "seven_day":{"utilization":58.0,"resets_at":"2026-11-04T16:00:00.177541+00:00"},
             "seven_day_opus":null,"extra_usage":{"is_enabled":false}}
            """;
        var at = DateTimeOffset.Parse("2026-11-04T08:40:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var usage = ClaudeUsage.FromAccountUsage(json, at)!;
        usage.FiveHour!.UsedPercent.ShouldBe(33);
        usage.FiveHour.ResetsAt!.Value.UtcDateTime.ShouldBe(new DateTime(2026, 11, 4, 12, 30, 0, 177, DateTimeKind.Utc).AddTicks(5190));
        usage.SevenDay!.UsedPercent.ShouldBe(58);
        ClaudeUsage.Summary(usage, at).Tooltip.ShouldBe(string.Join(Environment.NewLine, "5-hour limit: 33% used · resets in 3h 50m", "Weekly limit: 58% used · resets in 7h 20m"));
        ClaudeUsage.FromAccountUsage("""{"five_hour":null,"seven_day":null}""", at).ShouldBeNull();
        ClaudeUsage.FromAccountUsage("<html>", at).ShouldBeNull();
    }

    [Theory]
    [InlineData(8040, "2h 14m")]
    [InlineData(280000, "3d 5h")]
    [InlineData(90, "2m")]
    public void Reset_times_read_short(int seconds, string text) => ClaudeUsage.Until(TimeSpan.FromSeconds(seconds)).ShouldBe(text);
}
