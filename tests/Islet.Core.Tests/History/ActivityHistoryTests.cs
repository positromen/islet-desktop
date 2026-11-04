using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.History;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.History;

public sealed class ActivityHistoryTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly AgentSessionTracker _sessions = new();
    private readonly AgentHistory _agents;
    private readonly ActivityHistory _history;

    public ActivityHistoryTests()
    {
        var db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        _agents = new AgentHistory(db, _time);
        _history = new ActivityHistory(db, _agents, _time);
    }

    public void Dispose() => _temp.Dispose();

    private void Banner(string source, string title, ActivityPriority priority = ActivityPriority.Normal)
    {
        _history.Record(new ActivityRequest($"{source}.x", source, priority, title, "a subtitle that is never stored"));
        _time.Advance(TimeSpan.FromMinutes(1));
    }

    private void AgentStop(string message)
    {
        var e = AgentEvent.Parse("claude", $$"""{"session_id":"s1","cwd":"D:\\work\\islet","hook_event_name":"Stop","last_assistant_message":"{{message}}"}""", [], _time.GetUtcNow());
        _agents.Record(e, _sessions.Apply(e));
        _time.Advance(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Banners_and_agent_events_come_back_as_one_list_newest_first()
    {
        Banner("notify", "Build done", ActivityPriority.High);
        AgentStop("All tests pass");
        Banner("timer", "Tea · time's up");

        var all = _history.Search(null);
        all.Select(i => i.Source).ShouldBe(["timer", "agent", "notify"]);
        all[2].Title.ShouldBe("Build done");
        all[2].Detail.ShouldBe("High");
        all[1].Detail.ShouldBe("islet");
    }

    [Fact]
    public void Search_finds_banners_by_title_and_agents_by_their_summary()
    {
        Banner("notify", "Build done");
        Banner("usb", "Test drive connected");
        AgentStop("Build finished cleanly");

        _history.Search("build").Select(i => i.Source).ShouldBe(["agent", "notify"]);
        _history.Search("drive").Single().Title.ShouldBe("Test drive connected");
        _history.Search("100%").ShouldBeEmpty();
    }

    [Fact]
    public void Ambient_items_osds_and_agent_activity_are_not_recorded_twice_or_at_all()
    {
        Banner("timer", "Tea 4:59", ActivityPriority.Ambient);
        Banner("volume", "Volume 40%", ActivityPriority.High);
        Banner("agent", "Running npm test", ActivityPriority.Low);
        _history.Search(null).ShouldBeEmpty();
    }

    [Fact]
    public void Retention_drops_old_banners()
    {
        Banner("notify", "Old one");
        _time.Advance(TimeSpan.FromDays(40));
        Banner("notify", "New one");
        _history.Prune(30).ShouldBe(1);
        _history.Search(null).Single().Title.ShouldBe("New one");
    }
}
