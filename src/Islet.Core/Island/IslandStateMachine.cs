namespace Islet.Core.Island;

/// <summary>
/// ISL-03 / ISL-10: Collapsed → Peek → Expanded (+ Pinned). Hover peeks after the hover delay;
/// leaving collapses a peek after a short grace and an expanded island after the auto-collapse
/// delay; pinned never auto-collapses. Timers come from <see cref="TimeProvider"/>, so
/// <see cref="Changed"/> may fire on a pool thread.
/// </summary>
public sealed class IslandStateMachine : IDisposable
{
    public static readonly TimeSpan PeekGrace = TimeSpan.FromMilliseconds(300);

    private readonly Lock _gate = new();
    private readonly ITimer _hoverTimer;
    private readonly ITimer _collapseTimer;

    public IslandStateMachine(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _hoverTimer = time.CreateTimer(_ => OnHoverElapsed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _collapseTimer = time.CreateTimer(_ => OnCollapseElapsed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public event EventHandler? Changed;

    public IslandState State { get; private set; } = IslandState.Collapsed;

    public bool Pinned { get; private set; }

    public bool PointerInside { get; private set; }

    /// <summary>
    /// While the island has keyboard focus (opened with the shortcut) it doesn't auto-collapse;
    /// Esc or a click elsewhere closes it. Losing focus restarts the countdown.
    /// </summary>
    public bool KeyboardFocused
    {
        get;
        set
        {
            lock (_gate)
            {
                field = value;
                if (value)
                {
                    _collapseTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                }
                else if (State == IslandState.Expanded && !Pinned && !PointerInside)
                {
                    _collapseTimer.Change(AutoCollapse, Timeout.InfiniteTimeSpan);
                }
            }
        }
    }

    public TimeSpan HoverDelay { get; set; } = TimeSpan.FromMilliseconds(150);

    public TimeSpan AutoCollapse { get; set; } = TimeSpan.FromSeconds(3);

    public void PointerEntered()
    {
        lock (_gate)
        {
            PointerInside = true;
            _collapseTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (State == IslandState.Collapsed)
            {
                _hoverTimer.Change(HoverDelay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    public void PointerExited()
    {
        lock (_gate)
        {
            PointerInside = false;
            _hoverTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (State == IslandState.Peek)
            {
                _collapseTimer.Change(PeekGrace, Timeout.InfiniteTimeSpan);
            }
            else if (State == IslandState.Expanded && !Pinned && !KeyboardFocused)
            {
                _collapseTimer.Change(AutoCollapse, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>Single click: expand, or collapse when already expanded.</summary>
    public void Click() => Set(State == IslandState.Expanded ? IslandState.Collapsed : IslandState.Expanded, pinned: false);

    /// <summary>Double click: pin open, or unpin.</summary>
    public void DoubleClick() => Set(IslandState.Expanded, pinned: !Pinned);

    /// <summary>The shortcut: open (keeping focus is the window's job) or close.</summary>
    public void Toggle() => Click();

    public void Escape() => Set(IslandState.Collapsed, pinned: false);

    /// <summary>A click outside the island. Pinned stays open.</summary>
    public void ClickAway()
    {
        if (!Pinned && State != IslandState.Collapsed)
        {
            Set(IslandState.Collapsed, pinned: false);
        }
    }

    public void Dispose()
    {
        _hoverTimer.Dispose();
        _collapseTimer.Dispose();
    }

    private void OnHoverElapsed()
    {
        lock (_gate)
        {
            if (!PointerInside || State != IslandState.Collapsed)
            {
                return;
            }
        }

        Set(IslandState.Peek, Pinned);
    }

    private void OnCollapseElapsed()
    {
        lock (_gate)
        {
            if (PointerInside || Pinned || KeyboardFocused)
            {
                return;
            }
        }

        Set(IslandState.Collapsed, pinned: false);
    }

    private void Set(IslandState state, bool pinned)
    {
        lock (_gate)
        {
            _hoverTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _collapseTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (state == State && pinned == Pinned)
            {
                return;
            }

            State = state;
            Pinned = pinned && state == IslandState.Expanded;

            // Opened while the pointer is already gone (shortcut, click then leave): start the countdown.
            if (State == IslandState.Expanded && !Pinned && !PointerInside && !KeyboardFocused)
            {
                _collapseTimer.Change(AutoCollapse, Timeout.InfiniteTimeSpan);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
