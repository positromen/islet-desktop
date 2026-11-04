using System.Globalization;
using Islet.Core.Activities;
using Islet.Core.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Notifications;

public sealed class IdleMessageTests
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private static readonly DateTime Wednesday = new(2026, 11, 4, 0, 0, 0);

    [Theory]
    [InlineData(4, "Working late")]
    [InlineData(5, "Good morning")]
    [InlineData(11, "Good morning")]
    [InlineData(12, "Good afternoon")]
    [InlineData(17, "Good evening")]
    [InlineData(22, "Working late")]
    public void Greetings_follow_the_time_of_day(int hour, string expected) =>
        IdleMessage.For(new IdleMessageSettings { Mode = IdleMessageMode.Greeting }, Wednesday.AddHours(hour), India).ShouldBe(expected);

    [Fact]
    public void A_name_joins_the_greeting() =>
        IdleMessage.For(new IdleMessageSettings { Mode = IdleMessageMode.Greeting, GreetingName = " Siddhesh " }, Wednesday.AddHours(9), India).ShouldBe("Good morning, Siddhesh");

    [Fact]
    public void The_date_and_a_custom_line_read_as_set()
    {
        IdleMessage.For(new IdleMessageSettings { Mode = IdleMessageMode.Date }, Wednesday.AddHours(9), India).ShouldBe("Wed 4 Nov");
        IdleMessage.For(new IdleMessageSettings { Mode = IdleMessageMode.Custom, CustomText = "Ship it\nfriday" }, Wednesday, India).ShouldBe("Ship it friday");
        IdleMessage.For(new IdleMessageSettings { Mode = IdleMessageMode.Custom, CustomText = new string('x', 60) }, Wednesday, India)!.Length.ShouldBe(IdleMessageSettings.MaxLength);
        IdleMessage.For(new IdleMessageSettings { Mode = IdleMessageMode.Custom, CustomText = "  " }, Wednesday, India).ShouldBeNull();
        IdleMessage.For(new IdleMessageSettings(), Wednesday, India).ShouldBeNull();
    }

    [Fact]
    public void It_changes_only_at_greeting_boundaries_or_midnight()
    {
        IdleMessage.NextChange(new IdleMessageSettings { Mode = IdleMessageMode.Greeting }, Wednesday.AddHours(9.5)).ShouldBe(Wednesday.AddHours(12));
        IdleMessage.NextChange(new IdleMessageSettings { Mode = IdleMessageMode.Greeting }, Wednesday.AddHours(23)).ShouldBe(Wednesday.AddDays(1).AddHours(5));
        IdleMessage.NextChange(new IdleMessageSettings { Mode = IdleMessageMode.Date }, Wednesday.AddHours(9)).ShouldBe(Wednesday.AddDays(1));
        IdleMessage.NextChange(new IdleMessageSettings { Mode = IdleMessageMode.Custom }, Wednesday).ShouldBeNull();
    }

    [Fact]
    public void Any_other_ambient_item_wins_over_the_idle_line()
    {
        using var engine = new ActivityEngine(new FakeTimeProvider(), NullLogger<ActivityEngine>.Instance);
        engine.Post(new ActivityRequest("readings", "status", ActivityPriority.Ambient, "CPU 5%"));
        engine.Post(new ActivityRequest("idle", "idle", ActivityPriority.Ambient, "Good morning", AmbientRank: AmbientRanks.Idle));
        engine.Current.Ambient!.Id.ShouldBe("readings");
        engine.Dismiss("readings");
        engine.Current.Ambient!.Id.ShouldBe("idle");
    }
}
