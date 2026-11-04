using Islet.Core.Activities;
using Islet.Core.Notifications;

namespace Islet.Core.Tests.Notifications;

public sealed class NotificationPolicyTests
{
    private static ActivityRequest Banner(string source = "agent", ActivityPriority priority = ActivityPriority.Normal, string title = "Done · islet", string? sound = "done") =>
        new($"{source}.1", source, priority, title, "Claude finished.", Sound: sound);

    private static NotificationSettings With(SourceRule rule) => new() { Sources = [rule] };

    [Fact]
    public void Without_rules_a_banner_passes_with_its_own_sound()
    {
        var decision = NotificationPolicy.Apply(Banner(), new NotificationSettings(), quiet: false);
        decision.Request.ShouldBe(Banner());
        (decision.Sound, decision.Volume).ShouldBe(("done", 80));
    }

    [Fact]
    public void A_source_switched_off_is_dropped_unless_critical()
    {
        var settings = With(new SourceRule { Source = "agent", Enabled = false });
        NotificationPolicy.Apply(Banner(), settings, false).Request.ShouldBeNull();
        NotificationPolicy.Apply(Banner(priority: ActivityPriority.Critical), settings, false).Request.ShouldNotBeNull();
        NotificationPolicy.Apply(Banner(source: "usb"), settings, false).Request.ShouldNotBeNull();
    }

    [Fact]
    public void Muted_keywords_hide_banners_case_insensitively()
    {
        var settings = new NotificationSettings { MutedKeywords = ["NIGHTLY"] };
        NotificationPolicy.Apply(Banner(title: "Nightly backup finished"), settings, false).DroppedBecause.ShouldBe("muted keyword");
        NotificationPolicy.Apply(Banner(title: "Build done"), settings, false).Request.ShouldNotBeNull();
        NotificationPolicy.MutedBy(Banner(title: "x") with { Subtitle = "nightly run" }, ["nightly"]).ShouldBe("nightly");
        NotificationPolicy.MutedBy(Banner(), ["a"]).ShouldBeNull();
    }

    [Fact]
    public void A_priority_mapping_moves_a_source_up_or_down()
    {
        NotificationPolicy.Apply(Banner(), With(new SourceRule { Source = "agent", Priority = "low" }), false).Request!.Priority.ShouldBe(ActivityPriority.Low);
        NotificationPolicy.Apply(Banner(source: "notify"), With(new SourceRule { Source = "notify", Priority = "critical" }), false).Request!.Priority.ShouldBe(ActivityPriority.Critical);
    }

    [Fact]
    public void Sounds_follow_the_rule_and_go_quiet_in_quiet_hours()
    {
        NotificationPolicy.Apply(Banner(), With(new SourceRule { Source = "agent", Sound = "none" }), false).Sound.ShouldBeNull();
        NotificationPolicy.Apply(Banner(), With(new SourceRule { Source = "agent", Sound = @"C:\Sounds\ding.wav", Volume = 140 }), false).ShouldSatisfyAllConditions(
            d => d.Sound.ShouldBe(@"C:\Sounds\ding.wav"),
            d => d.Volume.ShouldBe(100));
        NotificationPolicy.Apply(Banner(sound: "default"), new NotificationSettings(), false).Sound.ShouldBe("chime");
        NotificationPolicy.Apply(Banner(), new NotificationSettings(), quiet: true).Sound.ShouldBeNull();
        NotificationPolicy.Apply(Banner(priority: ActivityPriority.Critical), new NotificationSettings(), quiet: true).Sound.ShouldBe("done");
    }

    [Fact]
    public void Ambient_items_and_the_volume_osd_are_never_touched()
    {
        var settings = new NotificationSettings { Sources = [new SourceRule { Source = "timer", Enabled = false }, new SourceRule { Source = "volume", Enabled = false }], MutedKeywords = ["timer", "Volume"] };
        NotificationPolicy.Apply(Banner(source: "timer", priority: ActivityPriority.Ambient, title: "Tea timer 4:59"), settings, false).Request.ShouldNotBeNull();
        NotificationPolicy.Apply(Banner(source: "volume", priority: ActivityPriority.High, title: "Volume 40%"), settings, false).Request.ShouldNotBeNull();
    }

    [Fact]
    public void A_sound_on_its_own_obeys_the_same_rules()
    {
        NotificationPolicy.Sound("agent", "attention", ActivityPriority.Normal, new NotificationSettings(), false).Sound.ShouldBe("attention");
        NotificationPolicy.Sound("agent", "attention", ActivityPriority.Normal, With(new SourceRule { Source = "agent", Enabled = false }), false).Sound.ShouldBeNull();
        NotificationPolicy.Sound("agent", "attention", ActivityPriority.Normal, new NotificationSettings(), quiet: true).Sound.ShouldBeNull();
    }

    [Theory]
    [InlineData("22:00", "07:00", "23:30", true)]
    [InlineData("22:00", "07:00", "06:59", true)]
    [InlineData("22:00", "07:00", "07:00", false)]
    [InlineData("22:00", "07:00", "12:00", false)]
    [InlineData("13:00", "14:00", "13:30", true)]
    [InlineData("13:00", "14:00", "14:30", false)]
    [InlineData("09:00", "09:00", "09:00", false)]
    [InlineData("bad", "07:00", "03:00", false)]
    public void Quiet_hours_handle_midnight(string start, string end, string now, bool quiet) =>
        NotificationPolicy.InQuietHours(new QuietHours { Enabled = true, Start = start, End = end }, TimeOnly.Parse(now, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(quiet);

    [Fact]
    public void Quiet_hours_off_are_never_quiet_and_the_next_change_is_found()
    {
        NotificationPolicy.InQuietHours(new QuietHours { Enabled = false }, new TimeOnly(23, 0)).ShouldBeFalse();
        var hours = new QuietHours { Enabled = true, Start = "22:00", End = "07:00" };
        var evening = new DateTimeOffset(2026, 11, 4, 21, 0, 0, TimeSpan.FromHours(5.5));
        NotificationPolicy.NextQuietChange(hours, evening).ShouldBe(evening.AddHours(1));
        NotificationPolicy.NextQuietChange(hours, evening.AddHours(2)).ShouldBe(new DateTimeOffset(2026, 11, 5, 7, 0, 0, TimeSpan.FromHours(5.5)));
        NotificationPolicy.NextQuietChange(new QuietHours(), evening).ShouldBeNull();
    }

    [Fact]
    public void Settings_compare_by_value_and_tidy_themselves()
    {
        var a = new NotificationSettings { MutedKeywords = ["build", " BUILD ", "x"], Sources = [new SourceRule { Source = "agent", Volume = 300 }] }.Normalized();
        a.MutedKeywords.ShouldBe(["build"]);
        a.Sources[0].Volume.ShouldBe(100);
        a.ShouldBe(new NotificationSettings { MutedKeywords = ["build"], Sources = [new SourceRule { Source = "agent", Volume = 100 }] });
    }
}
