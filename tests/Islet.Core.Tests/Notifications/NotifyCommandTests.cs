using Islet.Core.Activities;
using Islet.Core.Notifications;

namespace Islet.Core.Tests.Notifications;

public sealed class NotifyCommandTests
{
    [Fact]
    public void A_full_command_line_parses()
    {
        var (message, error) = NotifyCommand.Parse(["--title", "Build done", "--body", "All 482 tests pass", "--icon", "Check", "--priority", "HIGH", "--sound", "chime"]);
        error.ShouldBeNull();
        message.ShouldBe(new NotifyMessage("Build done", "All 482 tests pass", "check", "high", "chime", null));
    }

    [Theory]
    [InlineData(new string[0], "--title is required")]
    [InlineData(new[] { "--title" }, "needs a value")]
    [InlineData(new[] { "--title", "--body", "x" }, "needs a value")]
    [InlineData(new[] { "--title", "x", "--icon", "skull" }, "Unknown icon")]
    [InlineData(new[] { "--title", "x", "--priority", "critical" }, "low, normal or high")]
    [InlineData(new[] { "--title", "x", "--colour", "red" }, "Unknown option")]
    public void Bad_command_lines_say_why(string[] args, string expected) => NotifyCommand.Parse(args).Error!.ShouldContain(expected);

    [Fact]
    public void A_template_can_stand_in_for_the_title() => NotifyCommand.Parse(["--template", "deploy"]).Message!.Template.ShouldBe("deploy");

    [Fact]
    public void Text_is_one_clean_line_and_clipped()
    {
        NotifyCommand.Clip("Line one\r\nline\ttwo\u0007", 80).ShouldBe("Line one line two");
        var clipped = NotifyCommand.Clip(new string('a', 120), NotifyCommand.TitleMax)!;
        clipped.Length.ShouldBe(NotifyCommand.TitleMax);
        clipped.ShouldEndWith("…");
        NotifyCommand.Clip("   ", 10).ShouldBeNull();
    }

    [Fact]
    public void A_message_becomes_a_banner()
    {
        var banner = NotifyBanner.For(new NotifyMessage("Build done", "All green", "check", "high"), null, 7)!;
        banner.Id.ShouldBe("notify.7");
        banner.Source.ShouldBe("notify");
        banner.Priority.ShouldBe(ActivityPriority.High);
        banner.Subtitle.ShouldBe("All green");
        banner.GlowColor.ShouldBe("#3DDC84");
        banner.Duration.ShouldBe(TimeSpan.FromSeconds(10));
        banner.Sound.ShouldBe("default");
    }

    [Fact]
    public void The_template_fills_gaps_and_the_message_wins()
    {
        var template = new NotifyTemplate { Name = "deploy", Title = "Deployed", Icon = "rocket", Priority = "low", Sound = "none" };
        var fromTemplate = NotifyBanner.For(new NotifyMessage(null, Template: "deploy"), template, 1)!;
        (fromTemplate.Title, fromTemplate.Priority, fromTemplate.Sound).ShouldBe(("Deployed", ActivityPriority.Low, (string?)null));

        var overridden = NotifyBanner.For(new NotifyMessage("Deploy failed", Icon: "error", Priority: "high", Template: "deploy"), template, 2)!;
        (overridden.Title, overridden.Priority, overridden.GlowColor).ShouldBe(("Deploy failed", ActivityPriority.High, (string?)"#FF5A5F"));
    }

    [Fact]
    public void A_script_can_never_ask_for_critical()
    {
        var banner = NotifyBanner.For(new NotifyMessage("Hi", Priority: "critical"), null, 1)!;
        banner.Priority.ShouldBe(ActivityPriority.Normal);
        NotifyBanner.For(new NotifyMessage("  "), null, 1).ShouldBeNull();
    }
}
