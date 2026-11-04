using Islet.Core.Activities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Activities;

public sealed class ActivityEngineTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly ActivityEngine _engine;

    public ActivityEngineTests() => _engine = new ActivityEngine(_time, NullLogger<ActivityEngine>.Instance);

    public void Dispose() => _engine.Dispose();

    private static ActivityRequest Make(string id, ActivityPriority priority, TimeSpan? duration = null, string? coalesce = null) =>
        new(id, "test", priority, id, Duration: duration, CoalesceKey: coalesce);

    private string? Owner => _engine.Current.Owner?.Id;

    [Fact]
    public void Highest_priority_owns_the_island()
    {
        _engine.Post(Make("low", ActivityPriority.Low));
        _time.Advance(TimeSpan.FromSeconds(2));
        _engine.Post(Make("high", ActivityPriority.High));

        Owner.ShouldBe("high");
    }

    [Fact]
    public void Equal_priority_newest_wins_after_the_minimum_time()
    {
        _engine.Post(Make("a", ActivityPriority.Normal));
        _time.Advance(TimeSpan.FromSeconds(2));

        _engine.Post(Make("b", ActivityPriority.Normal));

        Owner.ShouldBe("b");
    }

    [Fact]
    public void Owner_keeps_the_island_for_the_minimum_time()
    {
        _engine.Post(Make("a", ActivityPriority.Normal));
        _time.Advance(TimeSpan.FromSeconds(0.5));

        _engine.Post(Make("b", ActivityPriority.High));
        Owner.ShouldBe("a");

        _time.Advance(TimeSpan.FromSeconds(1));
        Owner.ShouldBe("b");
    }

    [Fact]
    public void Critical_interrupts_at_once()
    {
        _engine.Post(Make("a", ActivityPriority.High));
        _time.Advance(TimeSpan.FromSeconds(0.2));

        _engine.Post(Make("alarm", ActivityPriority.Critical));

        Owner.ShouldBe("alarm");
    }

    [Fact]
    public void Do_not_disturb_lets_only_critical_through()
    {
        _engine.DoNotDisturb = true;

        _engine.Post(Make("normal", ActivityPriority.Normal));
        Owner.ShouldBeNull();

        _engine.Post(Make("alarm", ActivityPriority.Critical));
        Owner.ShouldBe("alarm");
    }

    [Fact]
    public void Queued_items_show_when_do_not_disturb_ends()
    {
        _engine.DoNotDisturb = true;
        _engine.Post(Make("normal", ActivityPriority.Normal));

        _engine.DoNotDisturb = false;

        Owner.ShouldBe("normal");
    }

    [Fact]
    public void Timed_activity_expires_after_its_time_on_screen()
    {
        _engine.Post(Make("toast", ActivityPriority.Normal, TimeSpan.FromSeconds(3)));
        _time.Advance(TimeSpan.FromSeconds(2.9));
        Owner.ShouldBe("toast");

        _time.Advance(TimeSpan.FromSeconds(0.2));

        Owner.ShouldBeNull();
    }

    [Fact]
    public void Expiry_hands_the_island_to_the_next_item()
    {
        _engine.Post(Make("background", ActivityPriority.Low));
        _time.Advance(TimeSpan.FromSeconds(2));
        _engine.Post(Make("toast", ActivityPriority.High, TimeSpan.FromSeconds(2)));

        _time.Advance(TimeSpan.FromSeconds(2.1));

        Owner.ShouldBe("background");
    }

    [Fact]
    public void Same_coalesce_key_updates_in_place()
    {
        _engine.Post(Make("build-1", ActivityPriority.Normal, coalesce: "build"));
        _engine.Post(new ActivityRequest("build-2", "test", ActivityPriority.Normal, "Build 80%", CoalesceKey: "build"));

        _engine.Current.Queued.ShouldBe(1);
        _engine.Current.Owner!.Title.ShouldBe("Build 80%");
    }

    [Fact]
    public void Ambient_takes_the_side_slot_not_the_pill()
    {
        _engine.Post(Make("music", ActivityPriority.Ambient));

        Owner.ShouldBeNull();
        _engine.Current.Ambient!.Id.ShouldBe("music");

        _engine.Post(Make("alert", ActivityPriority.Normal));
        Owner.ShouldBe("alert");
        _engine.Current.Ambient!.Id.ShouldBe("music");
    }

    [Fact]
    public void The_highest_ranked_ambient_item_gets_the_slot_however_often_others_update()
    {
        _engine.Post(Make("countdown", ActivityPriority.Ambient) with { AmbientRank = AmbientRanks.Countdown });
        _engine.Post(Make("readings", ActivityPriority.Ambient) with { AmbientRank = AmbientRanks.Readings });
        _engine.Post(Make("readings", ActivityPriority.Ambient) with { Title = "CPU 20%", AmbientRank = AmbientRanks.Readings });
        _engine.Current.Ambient!.Id.ShouldBe("countdown");

        _engine.Post(Make("timer", ActivityPriority.Ambient) with { AmbientRank = AmbientRanks.Timer });
        _engine.Current.Ambient!.Id.ShouldBe("timer");

        _engine.Dismiss("timer");
        _engine.Dismiss("countdown");
        _engine.Current.Ambient!.Id.ShouldBe("readings");
    }

    [Fact]
    public void Queue_cap_drops_the_oldest_low_item()
    {
        _engine.Post(Make("owner", ActivityPriority.High));
        _engine.Post(Make("old-low", ActivityPriority.Low));
        for (var i = 0; i < ActivityEngine.QueueCap; i++)
        {
            _engine.Post(Make($"n{i}", ActivityPriority.Normal));
        }

        _engine.Current.Queued.ShouldBe(ActivityEngine.QueueCap);
        _engine.Dismiss("owner");
        _time.Advance(TimeSpan.FromSeconds(2));
        Owner.ShouldNotBe("old-low");
    }

    [Fact]
    public void Dismiss_removes_the_owner()
    {
        _engine.Post(Make("a", ActivityPriority.Normal));

        _engine.Dismiss("a");

        Owner.ShouldBeNull();
    }

    [Fact]
    public void Changed_fires_only_on_real_changes()
    {
        var count = 0;
        _engine.Changed += (_, _) => count++;

        _engine.Post(Make("a", ActivityPriority.Normal));
        _engine.Post(Make("a", ActivityPriority.Normal));

        count.ShouldBe(1);
    }
}
