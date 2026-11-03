using Islet.Core.Island;

namespace Islet.Core.Tests.Island;

public class IslandModuleSetTests
{
    private readonly List<string> _created = [];
    private readonly List<string> _events = [];

    private IslandModuleRegistration Reg(string id, int order) =>
        new(id, order, () =>
        {
            _created.Add(id);
            return new FakeModule(id, order, _events);
        });

    private IslandModuleRegistration[] All() => [Reg("calendar", 4), Reg("music", 1), Reg("status", 3), Reg("controls", 2)];

    [Fact]
    public void Modules_are_ordered_and_the_first_is_current()
    {
        using var set = new IslandModuleSet(All(), [], lastMode: null);

        set.Modules.Select(m => m.Id).ShouldBe(["music", "controls", "status", "calendar"]);
        set.Current!.Id.ShouldBe("music");
        _events.ShouldBe(["music+"]);
    }

    [Fact]
    public void Disabled_modules_are_never_created()
    {
        using var set = new IslandModuleSet(All(), ["Calendar", "status"], lastMode: null);

        _created.ShouldBe(["music", "controls"]);
        set.Modules.Count.ShouldBe(2);
    }

    [Fact]
    public void Last_mode_is_remembered()
    {
        using var set = new IslandModuleSet(All(), [], lastMode: "status");

        set.Current!.Id.ShouldBe("status");
    }

    [Fact]
    public void Next_and_previous_wrap_and_swap_activation()
    {
        using var set = new IslandModuleSet(All(), [], lastMode: "calendar");
        var directions = new List<int>();
        set.Switched += (_, d) => directions.Add(d);
        _events.Clear();

        set.Next();
        set.Current!.Id.ShouldBe("music");
        set.Previous();
        set.Current!.Id.ShouldBe("calendar");

        directions.ShouldBe([1, -1]);
        _events.ShouldBe(["calendar-", "music+", "music-", "calendar+"]);
    }

    [Fact]
    public void Select_reports_the_direction()
    {
        using var set = new IslandModuleSet(All(), [], lastMode: "status");
        var direction = 0;
        set.Switched += (_, d) => direction = d;

        set.Select("controls");

        set.Current!.Id.ShouldBe("controls");
        direction.ShouldBe(-1);
    }

    [Fact]
    public void All_disabled_leaves_no_current_module()
    {
        using var set = new IslandModuleSet(All(), ["music", "controls", "status", "calendar"], lastMode: "music");

        set.Current.ShouldBeNull();
        Should.NotThrow(set.Next);
    }

    [Fact]
    public void Dispose_deactivates_the_current_module()
    {
        var set = new IslandModuleSet(All(), [], lastMode: null);

        set.Dispose();

        _events.ShouldBe(["music+", "music-"]);
    }

    private sealed class FakeModule(string id, int order, List<string> events) : IIslandModule
    {
        public string Id => id;

        public string Title => id;

        public string Glyph => "";

        public int Order => order;

        public double ExpandedHeight => 180;

        public string PeekSummary => id;

        public object CreateExpandedView() => id;

        public void Activate() => events.Add(id + "+");

        public void Deactivate() => events.Add(id + "-");
    }
}
