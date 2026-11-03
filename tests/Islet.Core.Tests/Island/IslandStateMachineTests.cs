using Islet.Core.Island;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Island;

public sealed class IslandStateMachineTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly IslandStateMachine _machine;

    public IslandStateMachineTests() => _machine = new IslandStateMachine(_time);

    public void Dispose() => _machine.Dispose();

    private void Wait(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));

    [Fact]
    public void Hover_peeks_after_the_delay()
    {
        _machine.PointerEntered();
        Wait(0.1);
        _machine.State.ShouldBe(IslandState.Collapsed);

        Wait(0.06);

        _machine.State.ShouldBe(IslandState.Peek);
    }

    [Fact]
    public void Passing_over_quickly_does_not_peek()
    {
        _machine.PointerEntered();
        Wait(0.1);
        _machine.PointerExited();
        Wait(1);

        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Leaving_a_peek_collapses_after_the_grace()
    {
        _machine.PointerEntered();
        Wait(0.2);
        _machine.PointerExited();
        Wait(0.2);
        _machine.State.ShouldBe(IslandState.Peek);

        Wait(0.2);

        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Click_expands_and_click_again_collapses()
    {
        _machine.Click();
        _machine.State.ShouldBe(IslandState.Expanded);

        _machine.Click();
        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Expanded_auto_collapses_after_the_pointer_leaves()
    {
        _machine.PointerEntered();
        _machine.Click();
        _machine.PointerExited();
        Wait(2.9);
        _machine.State.ShouldBe(IslandState.Expanded);

        Wait(0.2);

        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Coming_back_cancels_the_auto_collapse()
    {
        _machine.PointerEntered();
        _machine.Click();
        _machine.PointerExited();
        Wait(2);
        _machine.PointerEntered();
        Wait(5);

        _machine.State.ShouldBe(IslandState.Expanded);
    }

    [Fact]
    public void Pinned_never_auto_collapses_or_closes_on_click_away()
    {
        _machine.PointerEntered();
        _machine.DoubleClick();
        _machine.PointerExited();
        Wait(60);
        _machine.ClickAway();

        _machine.State.ShouldBe(IslandState.Expanded);
        _machine.Pinned.ShouldBeTrue();
    }

    [Fact]
    public void Escape_closes_even_when_pinned()
    {
        _machine.DoubleClick();

        _machine.Escape();

        _machine.State.ShouldBe(IslandState.Collapsed);
        _machine.Pinned.ShouldBeFalse();
    }

    [Fact]
    public void Click_away_closes_an_unpinned_island()
    {
        _machine.Click();

        _machine.ClickAway();

        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Opened_by_shortcut_without_the_pointer_still_auto_collapses()
    {
        _machine.Toggle();
        Wait(3.1);

        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Keyboard_focus_holds_the_island_open()
    {
        _machine.Toggle();
        _machine.KeyboardFocused = true;
        Wait(10);
        _machine.State.ShouldBe(IslandState.Expanded);

        _machine.KeyboardFocused = false;
        Wait(3.1);

        _machine.State.ShouldBe(IslandState.Collapsed);
    }

    [Fact]
    public void Delays_apply_live()
    {
        _machine.HoverDelay = TimeSpan.Zero;
        _machine.PointerEntered();
        Wait(0.001);

        _machine.State.ShouldBe(IslandState.Peek);
    }

    [Fact]
    public void Changed_fires_once_per_change()
    {
        var count = 0;
        _machine.Changed += (_, _) => count++;

        _machine.Click();
        _machine.ClickAway();
        _machine.ClickAway();

        count.ShouldBe(2);
    }
}
