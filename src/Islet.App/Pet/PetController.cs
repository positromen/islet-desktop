using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Islet.App.Island;
using Islet.App.Motion;
using Islet.Core.Pet;
using Islet.Core.Settings;
using Islet.Platform.Displays;
using Microsoft.Extensions.Logging;

namespace Islet.App.Pet;

/// <summary>
/// PET-01: owns Pip's window and animator. Full-rate frames come from the render loop only while
/// something moves (walk, blink, expression change); otherwise a low-rate timer keeps the breathing
/// going, 12 fps awake and 10 fps asleep (PET-28). Hidden Pip costs nothing. UI thread only.
/// </summary>
public sealed class PetController(ISettingsService settings, RenderLoop renderLoop, IslandController island, ILogger<PetController> logger) : IAnimated, IDisposable
{
    public const double AwakeIdleFps = 12;
    public const double AsleepFps = 10;

    // Blinks and breathing are decoration, not security: a plain PRNG is right here.
#pragma warning disable CA5394
    private readonly PipAnimator _pip = new(new Random());
#pragma warning restore CA5394
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private PetWindow? _window;
    private DispatcherTimer? _idle;
    private TimeSpan _lastIdleTick;

    public bool IsShowing => _window?.IsVisible == true;

    public PipExpression Expression => _pip.Expression;

    public void Start()
    {
        settings.Changed += OnSettingsChanged;
        Apply(settings.Current.Pet.Normalized());
    }

    public void SetExpression(PipExpression expression)
    {
        _pip.SetExpression(expression);
        Wake();
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        StopIdle();
        renderLoop.Stop(this);
        _window?.Close();
        _window = null;
    }

    bool IAnimated.Tick(double seconds)
    {
        if (_window is null)
        {
            return false;
        }

        var busy = _pip.Tick(seconds);
        _window.Pip.Show(_pip.Pose);
        if (!busy)
        {
            StartIdle();
        }

        return busy;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Pet != e.Previous.Pet)
        {
            Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current.Pet.Normalized()));
        }
    }

    private void Apply(PetSettings pet)
    {
        if (!pet.Visible)
        {
            StopIdle();
            renderLoop.Stop(this);
            _window?.Hide();
            return;
        }

        if (_window is null)
        {
            _window = new PetWindow();
            _window.SetScale(pet.ScalePercent / 100.0);
            _window.Pip.SetAccent(island.Palette.Accent);
            PlaceHome();
            logger.LogInformation("{Pet} created at {Scale}%", Islet.Core.Branding.PetName, pet.ScalePercent);
        }
        else
        {
            _window.SetScale(pet.ScalePercent / 100.0);
        }

        _window.Opacity = pet.OpacityPercent / 100.0;
        if (!_window.IsVisible)
        {
            _window.Show();
        }

        Wake();
    }

    // Until the taskbar world arrives (M4 task 2): stand on the primary display's work area, right of centre.
    private void PlaceHome()
    {
        if (_window is null || Displays.All().FirstOrDefault(d => d.IsPrimary) is not { } display)
        {
            return;
        }

        var area = display.WorkArea;
        _window.PlaceGround(new Point(((area.Left + (area.Width * 0.78)) / display.Scale), area.Bottom / display.Scale));
    }

    private void Wake()
    {
        if (_window?.IsVisible != true)
        {
            return;
        }

        StopIdle();
        renderLoop.Start(this);
    }

    private void StartIdle()
    {
        var fps = _pip.Expression == PipExpression.Asleep ? AsleepFps : AwakeIdleFps;
        _idle ??= UiTimers.Create(TimeSpan.FromSeconds(1 / fps), (_, _) => OnIdleTick(), Application.Current.Dispatcher);
        _idle.Interval = TimeSpan.FromSeconds(1 / fps);
        _lastIdleTick = _clock.Elapsed;
        UiTimers.Start(_idle);
    }

    private void StopIdle()
    {
        if (_idle is not null)
        {
            UiTimers.Stop(_idle);
        }
    }

    private void OnIdleTick()
    {
        if (_window is null)
        {
            StopIdle();
            return;
        }

        var now = _clock.Elapsed;
        var busy = _pip.Tick((now - _lastIdleTick).TotalSeconds);
        _lastIdleTick = now;
        _window.Pip.Show(_pip.Pose);
        if (busy)
        {
            Wake();
        }
    }
}
