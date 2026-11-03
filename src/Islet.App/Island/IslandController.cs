using System.Windows;
using System.Windows.Media;
using Islet.App.Hosting;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Motion;
using Islet.Core.Settings;
using Islet.Platform.Displays;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Island;

/// <summary>
/// Owns the island windows, applies island settings live (style, theme, opacity, visibility)
/// and decides what shape each window springs toward. UI thread only.
/// </summary>
public sealed class IslandController(
    ISettingsService settings,
    RenderLoop renderLoop,
    AppInfo info,
    ILogger<IslandController> logger) : IDisposable
{
    private static readonly TimeSpan HideFade = TimeSpan.FromMilliseconds(400);

    private IslandWindow? _window;
    private readonly IslandState _state = IslandState.Collapsed;
    private int _hideVersion;

    public IslandSettings Settings => settings.Current.Island;

    public void Start()
    {
        settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Apply();
    }

    public void ToggleVisible() =>
        settings.Update(s => s with { Island = s.Island with { Visible = !s.Island.Visible } });

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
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

    // Windows theme or "animation effects" changed.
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
        if (!island.Visible)
        {
            _ = HideAnimatedAsync();
            return;
        }

        var window = EnsureWindow(island.Edge);
        window.ReducedMotion = info.SafeMode || !SystemParameters.ClientAreaAnimation;
        window.SetPalette(IslandPalette.Resolve(island, AccentFor(island)), island.Opacity / 100.0);
        if (!window.IsVisible)
        {
            _hideVersion++;
            window.SetTarget(IslandLayout.For(island.Style, IslandState.Hidden, island.Edge), SpringParameters.Smooth);
            window.Show();
            Place(window);
        }

        window.SetTarget(IslandLayout.For(island.Style, _state, island.Edge), SpringParameters.Smooth);
    }

    private IslandWindow EnsureWindow(IslandEdge edge)
    {
        if (_window is not null && _window.Edge == edge)
        {
            return _window;
        }

        _window?.Close();
        _window = new IslandWindow(renderLoop);
        _window.SetEdge(edge);
        var displays = Displays.All();
        var display = displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
        _window.DisplayName = display.DeviceName;

        // Rough DIP position so the window is created on the right display; Place() sets exact pixels.
        _window.Left = display.Bounds.Left / display.Scale;
        _window.Top = display.Bounds.Top / display.Scale;
        logger.LogInformation("Island window created on {Display} ({Edge}, scale {Scale})", display.DeviceName, edge, display.Scale);
        return _window;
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
        window.SetTarget(IslandLayout.For(Settings.Style, IslandState.Hidden, window.Edge), SpringParameters.Snappy);
        await Task.Delay(HideFade);
        if (version == _hideVersion && !Settings.Visible)
        {
            window.Hide();
            logger.LogInformation("Island hidden");
        }
    }

    private static Color AccentFor(IslandSettings island) => island.Accent switch
    {
        AccentSource.Custom => IslandPalette.ParseColor(island.CustomAccent, IslandPalette.Lagoon),
        _ => IslandPalette.Lagoon,
    };
}
