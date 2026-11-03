using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Hosting;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Motion;
using Islet.Core.Settings;
using Islet.Platform.Displays;
using Islet.Platform.Input;
using Islet.Platform.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Island;

/// <summary>
/// Owns the island windows, drives the state machine from pointer, click and keyboard input,
/// and applies island settings live. UI thread only (state-machine events are marshalled here).
/// </summary>
public sealed class IslandController : IDisposable
{
    private static readonly TimeSpan HideFade = TimeSpan.FromMilliseconds(400);

    private readonly ISettingsService _settings;
    private readonly RenderLoop _renderLoop;
    private readonly AppInfo _info;
    private readonly MouseClickWatcher _clicks;
    private readonly ILogger<IslandController> _logger;
    private readonly IslandStateMachine _machine = new(TimeProvider.System);
    private IslandWindow? _window;
    private IslandPalette? _palette;
    private int _hideVersion;
    private nint _focusToRestore;

    public IslandController(ISettingsService settings, RenderLoop renderLoop, AppInfo info, MouseClickWatcher clicks, ILogger<IslandController> logger)
    {
        _settings = settings;
        _renderLoop = renderLoop;
        _info = info;
        _clicks = clicks;
        _logger = logger;
        _machine.Changed += (_, _) => Application.Current.Dispatcher.BeginInvoke(OnStateChanged);
    }

    public IslandSettings Settings => _settings.Current.Island;

    public IslandState State => _machine.State;

    public void Start()
    {
        _settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Apply();
    }

    /// <summary>Tray "Show island" / "Hide island".</summary>
    public void ToggleVisible() =>
        _settings.Update(s => s with { Island = s.Island with { Visible = !s.Island.Visible } });

    /// <summary>Ctrl+Alt+I: open the island (taking keyboard focus if allowed) or close it.</summary>
    public void ToggleFromShortcut()
    {
        if (!Settings.Visible)
        {
            _settings.Update(s => s with { Island = s.Island with { Visible = true } });
        }

        var opening = _machine.State != IslandState.Expanded;
        if (opening && Settings.TakeFocusWithShortcut && _window is not null)
        {
            _focusToRestore = Focus.Foreground();
            if (Focus.Give(_window.Handle))
            {
                _window.Focus();
            }
        }

        _machine.Toggle();
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _machine.Dispose();
        _window?.Close();
        _window = null;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Previous.Island != e.Current.Island)
        {
            Application.Current.Dispatcher.BeginInvoke(Apply);
        }
    }

    // Windows theme, accent or "animation effects" changed.
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color)
        {
            Application.Current.Dispatcher.BeginInvoke(Apply);
        }
    }

    private void Apply()
    {
        var island = Settings;
        _machine.HoverDelay = TimeSpan.FromMilliseconds(island.HoverDelayMs);
        _machine.AutoCollapse = TimeSpan.FromSeconds(island.AutoCollapseSeconds);
        if (!island.Visible)
        {
            _machine.Escape();
            _ = HideAnimatedAsync();
            return;
        }

        var window = EnsureWindow(island.Edge);
        window.ReducedMotion = _info.SafeMode || !SystemParameters.ClientAreaAnimation;
        _palette = IslandPalette.Resolve(island, AccentFor(island));
        window.SetPalette(_palette, island.Opacity / 100.0);
        window.SetPeekText("Music · Nothing playing");
        window.SetExpandedContent(Placeholder("Nothing playing", "Start music in any app to see it here.", _palette));
        if (!window.IsVisible)
        {
            _hideVersion++;
            window.SetTarget(Target(IslandState.Hidden), IslandState.Collapsed, SpringParameters.Smooth);
            window.Show();
            Place(window);
        }

        window.SetTarget(Target(_machine.State), _machine.State, SpringParameters.Smooth);
    }

    private ShapeTarget Target(IslandState state) =>
        IslandLayout.For(Settings.Style, state, Settings.Edge, IslandLayout.DefaultExpandedWidth, 180);

    private void OnStateChanged()
    {
        if (_window is null || !Settings.Visible)
        {
            return;
        }

        var state = _machine.State;
        var motion = state == IslandState.Peek ? SpringParameters.Snappy : SpringParameters.Smooth;
        _window.SetTarget(Target(state), state, motion);
        _logger.LogDebug("Island {State}{Pinned}", state, _machine.Pinned ? " (pinned)" : string.Empty);

        if (state == IslandState.Expanded)
        {
            _ = _clicks.StartAsync((x, y) => Application.Current.Dispatcher.BeginInvoke(() => OnGlobalClick(x, y)));
        }
        else
        {
            _ = _clicks.StopAsync();
        }

        if (state == IslandState.Collapsed && _focusToRestore != 0)
        {
            Focus.Give(_focusToRestore);
            _focusToRestore = 0;
        }
    }

    private void OnGlobalClick(int x, int y)
    {
        if (_window is null || _machine.State != IslandState.Expanded)
        {
            return;
        }

        var point = _window.PointFromScreen(new Point(x, y));
        if (!_window.ShapeBounds.Contains(point))
        {
            _machine.ClickAway();
        }
    }

    private IslandWindow EnsureWindow(IslandEdge edge)
    {
        if (_window is not null && _window.Edge == edge)
        {
            return _window;
        }

        _window?.Close();
        var window = new IslandWindow(_renderLoop);
        window.SetEdge(edge);
        window.PointerEntered += (_, _) => _machine.PointerEntered();
        window.PointerExited += (_, _) => _machine.PointerExited();
        window.Clicked += (_, count) =>
        {
            if (count >= 2)
            {
                _machine.DoubleClick();
            }
            else if (_machine.State != IslandState.Expanded)
            {
                _machine.Click();
            }
        };
        window.KeyPressed += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _machine.Escape();
                e.Handled = true;
            }
        };

        var displays = Displays.All();
        var display = displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
        window.DisplayName = display.DeviceName;

        // Rough DIP position so the window is created on the right display; Place() sets exact pixels.
        window.Left = display.Bounds.Left / display.Scale;
        window.Top = display.Bounds.Top / display.Scale;
        _logger.LogInformation("Island window created on {Display} ({Edge}, scale {Scale})", display.DeviceName, edge, display.Scale);
        _window = window;
        return window;
    }

    private static void Place(IslandWindow window)
    {
        var display = Displays.All().FirstOrDefault(d => d.DeviceName == window.DisplayName)
            ?? Displays.ForWindow(window.Handle);
        if (display is null)
        {
            return;
        }

        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var width = (int)Math.Round(window.Width * scale);
        var height = (int)Math.Round(window.Height * scale);
        var b = display.Bounds;
        var (x, y) = window.Edge switch
        {
            IslandEdge.Left => (b.Left, b.Top + ((b.Height - height) / 2)),
            IslandEdge.Right => (b.Right - width, b.Top + ((b.Height - height) / 2)),
            _ => (b.Left + ((b.Width - width) / 2), b.Top),
        };
        Displays.Move(window.Handle, x, y);
    }

    private async Task HideAnimatedAsync()
    {
        if (_window is not { IsVisible: true } window)
        {
            return;
        }

        var version = ++_hideVersion;
        window.SetTarget(Target(IslandState.Hidden), IslandState.Collapsed, SpringParameters.Snappy);
        await Task.Delay(HideFade);
        if (version == _hideVersion && !Settings.Visible)
        {
            window.Hide();
            _logger.LogInformation("Island hidden");
        }
    }

    private static StackPanel Placeholder(string title, string body, IslandPalette palette) => new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        Children =
        {
            new TextBlock { Text = title, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = palette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = body, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13, Foreground = palette.TextSecondary, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center },
        },
    };

    private static Color AccentFor(IslandSettings island) => island.Accent switch
    {
        AccentSource.Custom => IslandPalette.ParseColor(island.CustomAccent, IslandPalette.Lagoon),
        _ => IslandPalette.Lagoon,
    };
}
