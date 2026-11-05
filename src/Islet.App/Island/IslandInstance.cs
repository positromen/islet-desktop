using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Themes;
using Islet.Core.Activities;
using Islet.Core.Island;
using Islet.Core.Motion;
using Islet.Platform.Displays;
using Islet.Platform.Windows;

namespace Islet.App.Island;

/// <summary>
/// The island on one display: its window, state machine, expanded view, position and optional
/// AppBar strip. The controller owns one per display in use. UI thread only.
/// </summary>
internal sealed class IslandInstance : IDisposable
{
    private static readonly TimeSpan HideFade = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan FullscreenFade = TimeSpan.FromMilliseconds(150);

    private readonly IslandHost _host;
    private readonly IslandStateMachine _machine = new(TimeProvider.System);
    private readonly ExpandedView _view;
    private readonly System.Windows.Threading.DispatcherTimer _spinner;
    private int _spinStep;
    private AppBarReservation? _appBar;
    private DisplayInfo _display;
    private double _along;
    private double _width;
    private int _hideVersion;
    private nint _focusToRestore;
    private IslandSuppression _suppression;
    private ActivityRequest? _activity;

    public IslandInstance(IslandHost host, DisplayInfo display, IslandEdge edge)
    {
        _host = host;
        _display = display;
        Window = new IslandWindow(host.RenderLoop);
        Window.SetEdge(edge);
        Window.DisplayName = display.DeviceName;
        Window.Left = display.Bounds.Left / display.Scale;
        Window.Top = display.Bounds.Top / display.Scale;
        _view = new ExpandedView(host.Modules, host.Palette, host.RenderLoop);
        Window.SetExpandedContent(_view);
        Wire();
        _machine.Changed += (_, _) => Application.Current.Dispatcher.BeginInvoke(OnStateChanged);
        _spinner = Motion.UiTimers.Create(Spinner.Interval, (_, _) =>
        {
            _spinStep++;
            UpdatePeekText();
        }, Window.Dispatcher);
    }

    public IslandWindow Window { get; }

    public string DisplayName => _display.DeviceName;

    public IslandEdge Edge => Window.Edge;

    public DisplayInfo Display => _display;

    public IslandState State => _machine.State;

    /// <summary>How far the island's target shape reaches from its edge, in DIPs (a decision card stays clear of it).</summary>
    public double Extent
    {
        get
        {
            var target = Target(_machine.State);
            return target.Gap + target.Across;
        }
    }

    public void Apply(DisplayInfo display, IslandSettings island, IslandPalette palette)
    {
        _display = display;
        _machine.HoverDelay = TimeSpan.FromMilliseconds(island.HoverDelayMs);
        _machine.AutoCollapse = TimeSpan.FromSeconds(island.AutoCollapseSeconds);
        var position = island.Positions.GetValueOrDefault(display.DeviceName) ?? new IslandPosition();
        _along = position.AlongEdge;
        _width = position.ExpandedWidth;
        UpdateSpinner();
        UpdateUsage();

        if (!island.Visible)
        {
            _machine.Escape();
            ReleaseAppBar();
            _ = HideAnimatedAsync();
            return;
        }

        Window.ReducedMotion = _host.ReducedMotion;
        _view.ReducedMotion = _host.ReducedMotion;
        Window.SetPalette(palette, island.Opacity / 100.0);
        _view.SetPalette(palette);
        UpdatePeekText();
        if (_suppression == IslandSuppression.Hidden)
        {
            return;
        }

        if (!Window.IsVisible)
        {
            _hideVersion++;
            Window.SetTarget(Target(IslandState.Hidden), IslandState.Collapsed, SpringParameters.Smooth);
            Window.Show();
        }

        Place();
        UpdateAppBar(island);
        Window.SetTarget(Target(_machine.State), ContentFor(_machine.State), SpringParameters.Smooth);
    }

    /// <summary>ISL-07/08: a fullscreen app hides the island here; a maximized window makes it Minimal.</summary>
    public void SetSuppression(IslandSuppression suppression)
    {
        if (suppression == _suppression)
        {
            return;
        }

        var was = _suppression;
        _suppression = suppression;
        _host.OnSuppressionChanged(this, suppression);
        UpdateSpinner();
        if (suppression == IslandSuppression.Hidden)
        {
            _machine.Escape();
            _ = FadeOutForFullscreenAsync();
            return;
        }

        if (!_host.Settings.Visible)
        {
            return;
        }

        if (was == IslandSuppression.Hidden || !Window.IsVisible)
        {
            _hideVersion++;
            Window.SetTarget(Target(IslandState.Hidden), IslandState.Collapsed, SpringParameters.Snappy);
            Window.Show();
            Place();
        }

        Window.SetTarget(Target(_machine.State), ContentFor(_machine.State), SpringParameters.Smooth);
    }

    /// <summary>Developer tools: open and pinned (no auto-collapse), or closed and unpinned.</summary>
    public void SetPinnedOpen(bool open)
    {
        if (open && !_machine.Pinned)
        {
            _machine.DoubleClick();
        }
        else if (!open)
        {
            _machine.Escape();
        }
    }

    public void ToggleFromShortcut(bool takeFocus)
    {
        if (_machine.State != IslandState.Expanded && takeFocus)
        {
            _focusToRestore = Focus.Foreground();
            if (Focus.Give(Window.Handle))
            {
                Window.Focus();
            }
        }

        Serilog.Log.Debug("Island input: shortcut");
        _machine.Toggle();
    }

    /// <summary>The activity that owns the island (or the ambient one); it widens the collapsed pill.</summary>
    public void SetActivity(ActivityRequest? activity)
    {
        var arrived = activity is not null && activity.Id != _activity?.Id;
        _activity = activity;
        UpdatePeekText();
        UpdateBanner();
        UpdateGlow();
        UpdateSpinner();
        if (Window.IsVisible && _machine.State == IslandState.Collapsed)
        {
            Window.SetTarget(Target(IslandState.Collapsed), ContentFor(IslandState.Collapsed), arrived ? SpringParameters.Snappy : SpringParameters.Smooth);
        }
    }

    /// <summary>The Claude usage ring beside the pill (new numbers from the status line).</summary>
    public void UpdateUsage()
    {
        var (used, tooltip) = _host.Usage;
        Window.SetUsage(used, tooltip);
    }

    // The activity's banner row; Now playing gets the cover and the track's colour.
    private void UpdateBanner()
    {
        var banner = _activity?.Banner;
        var accent = _activity?.GlowColor is { } hex ? IslandPalette.ParseColor(hex, _host.Palette.Accent) : _host.Palette.Accent;
        var art = banner?.Kind == BannerKind.NowPlaying ? _host.Artwork?.Image : null;
        Window.SetBanner(banner, _activity?.Glyph, accent, art);
    }

    /// <summary>An activity's colour wins; otherwise the ambient glow (artwork colour while music plays, ISL-14).</summary>
    public void UpdateGlow() =>
        Window.SetGlow(_activity?.GlowColor is { } hex ? IslandPalette.ParseColor(hex, IslandPalette.Lagoon) : _host.AmbientGlow);

    public bool IsShowing => Window.IsVisible && _suppression != IslandSuppression.Hidden && _host.Settings.Visible;

    public void SetBars(float[]? levels, System.Windows.Media.Color color) => Window.SetBars(levels, color);

    /// <summary>A module's summary changed (track change): refresh the peek line.</summary>
    public void OnModuleUpdated()
    {
        UpdatePeekText();
        UpdateBanner();
        UpdateGlow();
    }

    public void OnModeSwitched(int direction)
    {
        _view.ShowCurrent(direction);
        UpdatePeekText();
        if (_machine.State == IslandState.Expanded)
        {
            Window.SetTarget(Target(IslandState.Expanded), IslandState.Expanded, SpringParameters.Smooth);
        }
    }

    public void OnGlobalClick(int x, int y)
    {
        if (_machine.State == IslandState.Expanded && !Window.ShapeBounds.Contains(Window.PointFromScreen(new Point(x, y))))
        {
            Serilog.Log.Debug("Island input: click away at {X},{Y}", x, y);
            _machine.ClickAway();
        }
    }

    public void Dispose()
    {
        Motion.UiTimers.Stop(_spinner);
        ReleaseAppBar();
        _machine.Dispose();
        Window.SetExpandedContent(new object());
        Window.Close();
    }

    private IslandStyle EffectiveStyle =>
        _suppression == IslandSuppression.Compact && _machine.State == IslandState.Collapsed && _activity is null ? IslandStyle.Minimal : _host.Settings.Style;

    private ShapeTarget Target(IslandState state)
    {
        // An activity shows in the collapsed island at peek size (DESIGN.md §4.5), even when a
        // maximized window keeps the idle island Minimal: banners are brief and are the point.
        if (state == IslandState.Collapsed && _activity is not null)
        {
            state = IslandState.Peek;
        }

        // A banner row gets the prototype's pill size for its kind (top edge only).
        if (state == IslandState.Peek && _activity?.Banner is { } banner && Window.Edge == IslandEdge.Top)
        {
            var notch = _host.Settings.Style == IslandStyle.Notch;
            var (along, across) = ActivityBanner.PeekSize(banner.Kind, notch);
            return IslandLayout.For(_host.Settings.Style, IslandState.Peek, Window.Edge, _width) with { Along = along, Across = across, CornerRadius = notch ? 14 : across / 2 };
        }

        return IslandLayout.For(state == IslandState.Collapsed || state == IslandState.Hidden ? EffectiveStyle : _host.Settings.Style, state, Window.Edge, _width, _host.Modules.Current?.ExpandedHeight ?? 180);
    }

    private IslandState ContentFor(IslandState state) =>
        state == IslandState.Collapsed && _activity is not null ? IslandState.Peek : state;

    private void Wire()
    {
        Window.PointerEntered += (_, _) => _machine.PointerEntered();
        Window.PointerExited += (_, _) => _machine.PointerExited();
        Window.Clicked += (_, count) =>
        {
            Serilog.Log.Debug("Island input: click x{Count}", count);
            if (count >= 2)
            {
                _machine.DoubleClick();
            }
            else if (_machine.State != IslandState.Expanded)
            {
                if (_activity?.Id.StartsWith(Agents.AgentHub.ActivityPrefix, StringComparison.Ordinal) == true)
                {
                    _host.Modules.Select("agents");
                }

                _machine.Click();
            }
        };
        Window.KeyPressed += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape:
                    Serilog.Log.Debug("Island input: Escape");
                    _machine.Escape();
                    e.Handled = true;
                    break;
                case Key.Left or Key.Right or Key.Up or Key.Down when e.OriginalSource is System.Windows.Controls.TextBox:
                    break; // The caret moves; the tab stays.
                case Key.Left or Key.Up:
                    SwitchMode(-1);
                    e.Handled = true;
                    break;
                case Key.Right or Key.Down:
                    SwitchMode(+1);
                    e.Handled = true;
                    break;
                default:
                    break;
            }
        };
        Window.Wheel += (_, e) =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                SwitchMode(e.Delta < 0 ? +1 : -1);
                e.Handled = true;
            }
            else if (_machine.State != IslandState.Expanded || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                // MUS-20: wheel = master volume, Ctrl+wheel = the current player's own volume.
                _host.OnVolumeWheel(e.Delta, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                e.Handled = true;
            }
        };
        Window.UsageClicked += (_, _) =>
        {
            Serilog.Log.Debug("Island input: usage ring");
            _host.Modules.Select("agents");
            if (_machine.State != IslandState.Expanded)
            {
                _machine.Click();
            }
        };
        Window.MiddleClicked += (_, _) => _host.OnMiddleClick();
        Window.RightClicked += (_, _) => _host.ShowMenu(this, _machine.Pinned, () => _machine.DoubleClick());
        Window.KeyboardFocusChanged += (_, focused) => _machine.KeyboardFocused = focused;

        // TLS-22: a drag counts as the pointer being inside (no mouse events arrive during one).
        Window.AcceptsFiles = () => _host.AcceptsFiles;
        Window.FilesDragEntered += (_, _) =>
        {
            _machine.PointerEntered();
            if (_machine.State != IslandState.Expanded || _host.Modules.Current?.Id != "shelf")
            {
                _host.Modules.Select("shelf");
                if (_machine.State != IslandState.Expanded)
                {
                    _machine.Click();
                }
            }
        };
        Window.FilesDragLeft += (_, _) => _machine.PointerExited();
        Window.FilesDropped += (_, paths) =>
        {
            _machine.PointerExited();
            _host.OnFilesDropped(paths);
        };
        Window.DisplayChanged += (_, _) => Place();
        Window.MoveDragged += (_, screen) =>
        {
            var (w, h) = PixelSize();
            _along = IslandPlacementPlanner.AlongFor(Window.Edge, _display.Bounds, w, h, (int)screen.X, (int)screen.Y);
            Place();
        };
        Window.ResizeDragged += (_, delta) =>
        {
            _width = Math.Clamp(_width + delta, IslandLayout.MinExpandedWidth, IslandLayout.MaxExpandedWidth);
            Window.SetTarget(Target(_machine.State), _machine.State, SpringParameters.Snappy);
        };
        Window.DragEnded += (_, _) => _host.SavePosition(_display.DeviceName, new IslandPosition(_along, _width));
    }

    private void SwitchMode(int direction)
    {
        if (_machine.State != IslandState.Expanded)
        {
            return;
        }

        if (direction > 0)
        {
            _host.Modules.Next();
        }
        else
        {
            _host.Modules.Previous();
        }
    }

    private void OnStateChanged()
    {
        if (!_host.Settings.Visible)
        {
            return;
        }

        var state = _machine.State;
        Window.SetTarget(Target(state), ContentFor(state), state == IslandState.Peek ? SpringParameters.Snappy : SpringParameters.Smooth);
        _host.OnStateChanged(this, state, _machine.Pinned);
        UpdateSpinner();
        if (state == IslandState.Collapsed && _focusToRestore != 0)
        {
            Focus.Give(_focusToRestore);
            _focusToRestore = 0;
        }
    }

    private void UpdatePeekText()
    {
        if (_activity is { } activity)
        {
            var symbol = activity.Busy && !_host.ReducedMotion ? Spinner.Frame(_spinStep) : activity.Glyph;
            var glyph = symbol is null ? string.Empty : symbol + "  ";
            // Any activity text may hold line breaks (tool output); the peek line is always one line.
            var title = ActivityText.OneLine(activity.Title);
            var subtitle = ActivityText.OneLine(activity.Subtitle);
            Window.SetPeekText(string.IsNullOrEmpty(subtitle) ? glyph + title : $"{glyph}{title} · {subtitle}");
        }
        else if (_host.Modules.Current is { } module)
        {
            Window.SetPeekText($"{module.Title} · {module.PeekSummary}");
        }
    }

    // The spinner steps only while a busy activity's peek line is on screen; otherwise no timer runs.
    private void UpdateSpinner()
    {
        var spinning = _activity is { Busy: true } && !_host.ReducedMotion && IsShowing && ContentFor(_machine.State) == IslandState.Peek;
        if (spinning)
        {
            Motion.UiTimers.Start(_spinner);
        }
        else
        {
            Motion.UiTimers.Stop(_spinner);
        }
    }

    private (int Width, int Height) PixelSize()
    {
        var scale = VisualTreeHelper.GetDpi(Window).DpiScaleX;
        return ((int)Math.Round(Window.Width * scale), (int)Math.Round(Window.Height * scale));
    }

    private void Place()
    {
        if (!Window.IsVisible)
        {
            return;
        }

        var (w, h) = PixelSize();
        var (x, y) = IslandPlacementPlanner.WindowOrigin(Window.Edge, _display.Bounds, w, h, _along);
        Displays.Move(Window.Handle, x, y);
    }

    private void UpdateAppBar(IslandSettings island)
    {
        if (!island.ReserveSpace)
        {
            ReleaseAppBar();
            return;
        }

        var collapsed = IslandLayout.For(island.Style, IslandState.Collapsed, Window.Edge);
        var thickness = (int)Math.Ceiling((collapsed.Across + collapsed.Gap) * _display.Scale);
        _appBar ??= new AppBarReservation(Window.Handle);
        _appBar.Reserve(Window.Edge, _display.Bounds, thickness);
    }

    private void ReleaseAppBar()
    {
        _appBar?.Dispose();
        _appBar = null;
    }

    private async Task FadeOutForFullscreenAsync()
    {
        if (!Window.IsVisible)
        {
            return;
        }

        var version = ++_hideVersion;
        Window.SetTarget(Target(IslandState.Hidden), IslandState.Collapsed, SpringParameters.Snappy);
        await Task.Delay(FullscreenFade);
        if (version == _hideVersion && _suppression == IslandSuppression.Hidden)
        {
            Window.Hide();
        }
    }

    private async Task HideAnimatedAsync()
    {
        if (!Window.IsVisible)
        {
            return;
        }

        var version = ++_hideVersion;
        Window.SetTarget(Target(IslandState.Hidden), IslandState.Collapsed, SpringParameters.Snappy);
        await Task.Delay(HideFade);
        if (version == _hideVersion && !_host.Settings.Visible)
        {
            Window.Hide();
        }
    }
}
