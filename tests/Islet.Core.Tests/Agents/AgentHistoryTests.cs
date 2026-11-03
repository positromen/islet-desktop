using Islet.Core.Agents;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Agents;

public sealed class AgentHistoryTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly AgentSessionTracker _sessions = new();
    private readonly AgentHistory _history;

    public AgentHistoryTests()
    {
        var db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        _history = new AgentHistory(db, _time);
    }

    public void Dispose() => _temp.Dispose();

    private void Replay(string session, string cwd, string json)
    {
        var e = AgentEvent.Parse("claude", $$"""{"session_id":"{{session}}","cwd":"{{cwd.Replace(@"\", @"\\", StringComparison.Ordinal)}}",{{json.TrimStart('{')}}""", [], _time.GetUtcNow());
        _history.Record(e, _sessions.Apply(e));
        _time.Advance(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Sessions_and_events_are_recorded_and_searchable()
    {
        Replay("s1", @"D:\work\api-server", """{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_use_id":"t1","tool_input":{"command":"npm test"}}""");
        Replay("s2", @"D:\work\web-app", """{"hook_event_name":"PreToolUse","tool_name":"Edit","tool_use_id":"t2","tool_input":{"file_path":"D:/work/web-app/App.tsx"}}""");
        Replay("s1", @"D:\work\api-server", """{"hook_event_name":"Stop","last_assistant_message":"All tests pass."}""");

        _history.Search("npm").ShouldHaveSingleItem().Project.ShouldBe("api-server");
        _history.Search("web-app").ShouldHaveSingleItem().Summary!.ShouldContain("App.tsx");
        _history.Search(null).Count.ShouldBe(3);
        _history.Search(null)[0].Event.ShouldBe("Stop");

        var s1 = _history.Sessions().First(s => s.Id == "s1");
        s1.State.ShouldBe("Done");
        s1.LastMessage.ShouldBe("All tests pass.");
    }

    [Fact]
    public void Search_treats_wildcards_literally()
    {
        Replay("s1", @"D:\work\a", """{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_use_id":"t1","tool_input":{"command":"ls"}}""");

        _history.Search("%").ShouldBeEmpty();
        _history.Search("_").ShouldBeEmpty();
    }

    [Fact]
    public void Retention_drops_old_history()
    {
        Replay("old", @"D:\work\a", """{"hook_event_name":"Stop"}""");
        _time.Advance(TimeSpan.FromDays(31));
        Replay("new", @"D:\work\b", """{"hook_event_name":"Stop"}""");
        _history.RecordDecision("new", DecisionKind.Permission, "approved");

        _history.Prune(30).ShouldBe(1);

        _history.Search(null).ShouldHaveSingleItem().SessionId.ShouldBe("new");
        _history.Sessions().Select(s => s.Id).ShouldBe(["new"]);
    }

    [Theory]
    [InlineData(null, "terminal")]
    [InlineData("""{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}""", "approved")]
    [InlineData("""{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"deny","message":"no"}}}""", "denied")]
    [InlineData("""{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"ask"}}""", "terminal")]
    [InlineData("""{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}""", "approved")]
    public void Decision_outcomes(string? output, string outcome) => AgentDecisions.OutcomeOf(output).ShouldBe(outcome);
}
