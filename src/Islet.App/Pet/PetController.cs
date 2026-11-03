using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Islet.App.Island;
using Islet.App.Motion;
using Islet.Core.Island;
using Islet.Core.Pet;
using Islet.Core.Settings;
using Islet.Platform.Displays;
using Islet.Platform.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Pet;

/// <summary>
/// PET-01/02/04: owns Pip's window, animator and walker. Full-rate frames come from the render loop
/// only while something moves (walk, blink, expression change); otherwise a low-rate timer keeps
/// the breathing going, 12 fps awake and 10 fps asleep (PET-28). Pip stands on the taskbar's top
/// edge, re-asserts topmost when the foreground changes, and hides while a fullscreen app runs on
/// its display. Hidden Pip costs nothing. UI thread only.
/// </summary>
public sealed class PetController : IAnimated, IDisposable
{
    public const double AwakeIdleFps = 12;
    public const double AsleepFps = 10;

    private readonly ISettingsService _settings;
    private readonly RenderLoop _renderLoop;
    private readonly IslandController _island;
    private readonly ForegroundWatcher _foreground;
    private readonly ILogger<PetController> _logger;

    // Blinks, breathing and wandering are decoration, not security: a plain PRNG is right here.
#pragma warning disable CA5394
    private readonly Random _random = new();
#pragma warning restore CA5394
    private readonly PipAnimator _pip;
    private readonly PetWalker _walker = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private PetWindow? _window;
    private string? _character;
    private DispatcherTimer? _idle;
    private TimeSpan _lastIdleTick;
    private PetFloor _floor;
    private double _scale = 1;
    private bool _fullscreen;
    private double _restLeft = 2;
    private readonly PetPhysics _physics = new();
    private readonly DragTracker _drag = new();
    private PetActivity _activity = PetActivity.Standing;
    private Vector _grab;
    private bool _dragMoved;
    private double _landingLeft;
    private double _dizzyLeft;
    private IReadOnlyList<PetFloor> _floors = [];
    private string? _reaction;
    private double _reactionLeft;

    /// <summary>A press that moves less than this is a tap, not a drag (DIPs).</summary>
    private const double DragThreshold = 4;

    public PetController(ISettingsService settings, RenderLoop renderLoop, IslandController island, ForegroundWatcher foreground, ILogger<PetController> logger)
    {
        _settings = settings;
        _renderLoop = renderLoop;
        _island = island;
        _foreground = foreground;
        _logger = logger;
        _pip = new PipAnimator(_random);
    }

    public bool IsShowing => _window?.IsVisible == true;

    public PipExpression Expression => _pip.Expression;

    /// <summary>Set while a speech bubble is up (the sprite character plays its talking clip).</summary>
    public bool Talking { get; set; }

    /// <summary>Wanders on its own (task 4 replaces this with the behaviour picker).</summary>
    public bool Wandering { get; set; } = true;

    public void Start()
    {
        _settings.Changed += OnSettingsChanged;
        _foreground.Changed += OnForegroundChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Apply(_settings.Current.Pet.Normalized());
    }

    public void SetExpression(PipExpression expression)
    {
        _pip.SetExpression(expression);
        Wake();
    }

    /// <summary>Shows a one-shot reaction pose (laugh, cry, victory, …) for a while; walking stops for it.</summary>
    public void React(string clip, double seconds = 2.5)
    {
        _reaction = clip;
        _reactionLeft = seconds;
        _walker.Stop();
        Wake();
    }

    public void WalkTo(double x)
    {
        _walker.WalkTo(x);
        Wake();
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _foreground.Changed -= OnForegroundChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _ = _foreground.UseAsync(this, on: false);
        StopIdle();
        _renderLoop.Stop(this);
        _window?.Close();
        _window = null;
    }

    bool IAnimated.Tick(double seconds) => Step(seconds, idle: false);

    private bool Step(double seconds, bool idle)
    {
        if (_window is null)
        {
            return false;
        }

        if (_activity == PetActivity.Falling)
        {
            Fly(seconds);
        }
        else if (_activity == PetActivity.Landing)
        {
            _landingLeft -= seconds;
            if (_landingLeft <= 0)
            {
                _activity = PetActivity.Standing;
            }
        }
        else if (_activity == PetActivity.Held)
        {
            // The pointer moves the window; nothing to integrate.
        }
        else if (_walker.Walking)
        {
            if (_walker.Tick(seconds, _floor, _window.Pip.HalfWidth * _scale, _scale))
            {
                _restLeft = 3 + (_random.NextDouble() * 6);
            }

            Place();
        }
        else if (Wandering && idle && _activity == PetActivity.Standing)
        {
            _restLeft -= seconds;
            if (_restLeft <= 0)
            {
                Wander();
            }
        }

        if (_reactionLeft > 0)
        {
            _reactionLeft -= seconds;
            if (_reactionLeft <= 0)
            {
                _reaction = null;
            }
        }

        if (_dizzyLeft > 0)
        {
            _dizzyLeft -= seconds;
            if (_dizzyLeft <= 0 && _pip.Expression == PipExpression.Dizzy)
            {
                _pip.SetExpression(PipExpression.Neutral);
            }
        }

        var onGround = _activity is PetActivity.Standing or PetActivity.Walking or PetActivity.Talking;
        if (onGround)
        {
            _activity = _walker.Walking ? PetActivity.Walking : Talking ? PetActivity.Talking : PetActivity.Standing;
        }

        _pip.Walking = _walker.Walking && onGround;
        _pip.Facing = _walker.Facing;
        var busy = _pip.Tick(seconds) || !onGround || _dizzyLeft > 0 || _reactionLeft > 0;
        _window.Pip.Show(_pip.Pose, _pip.Expression, _activity, _reaction);
        if (!busy && !idle)
        {
            StartIdle();
        }
        else if (busy && idle)
        {
            Wake();
        }

        return busy;
    }

    private void OnPressed(Point pointer)
    {
        if (_window is null)
        {
            return;
        }

        // Catching works mid-flight too.
        _walker.Stop();
        _physics.Stop();
        _activity = PetActivity.Held;
        _dragMoved = false;
        _grab = _window.GroundPoint - pointer;
        _drag.Begin(_clock.Elapsed, pointer.X, pointer.Y);
        Wake();
    }

    private void OnDragged(Point pointer)
    {
        if (_window is null || _activity != PetActivity.Held)
        {
            return;
        }

        _drag.Move(_clock.Elapsed, pointer.X, pointer.Y);
        if (!_dragMoved && (_window.GroundPoint - _grab - pointer).Length < DragThreshold)
        {
            return;
        }

        _dragMoved = true;
        _window.PlaceGround(pointer + _grab);
        if (_drag.Shaken && _pip.Expression != PipExpression.Dizzy)
        {
            _logger.LogDebug("Pet shaken while dragged: dizzy");
            _pip.SetExpression(PipExpression.Dizzy);
            _dizzyLeft = 4;
        }

        Wake();
    }

    private void OnReleased(Point pointer)
    {
        if (_window is null || _activity != PetActivity.Held)
        {
            return;
        }

        if (!_dragMoved)
        {
            // A tap: a laugh and a little hop on the spot (petting arrives with M4 task 7).
            _activity = PetActivity.Standing;
            _pip.SetExpression(PipExpression.Happy);
            _pip.Squash(0.15);
            React("laugh", 1.6);
            return;
        }

        var (vx, vy) = _drag.ReleaseVelocity(_clock.Elapsed);
        var ground = _window.GroundPoint;
        _floors = [.. Displays.All().Select(PetWorld.FloorFor)];
        _physics.Throw(ground.X, ground.Y, vx, vy);
        _activity = PetActivity.Falling;
        Wake();
    }

    // PET-07: flight across displays; land on the floor of whichever display it comes down over.
    private void Fly(double seconds)
    {
        if (_window is null || _floors.Count == 0)
        {
            _activity = PetActivity.Standing;
            return;
        }

        var half = _window.Pip.HalfWidth * _scale;
        var floor = FloorUnder(_physics.X);
        var impact = _physics.Step(seconds, _floors.Min(f => f.Left) + half, _floors.Max(f => f.Right) - half, floor.Y);
        _window.PlaceGround(new Point(_physics.X, _physics.Y));
        if (impact is { } speed)
        {
            _floor = FloorUnder(_physics.X);
            _walker.X = _physics.X;
            _pip.Squash(PetPhysics.SquashFor(speed));
            _activity = PetActivity.Landing;
            _landingLeft = 0.5;
            _restLeft = 2 + (_random.NextDouble() * 3);
            Place();
        }
    }

    private PetFloor FloorUnder(double x) =>
        _floors.FirstOrDefault(f => x >= f.Left && x < f.Right) is { Display: not null } hit
            ? hit
            : _floors.MinBy(f => Math.Min(Math.Abs(x - f.Left), Math.Abs(x - f.Right)));

    // Placeholder wander until the behaviour picker (M4 task 4): a stroll to a random spot, a rest, repeat.
    private void Wander()
    {
        var span = _floor.Right - _floor.Left;
        var distance = (0.15 + (_random.NextDouble() * 0.35)) * span;
        var direction = _walker.X - _floor.Left < span * 0.25 ? 1 : _floor.Right - _walker.X < span * 0.25 ? -1 : _random.Next(2) == 0 ? -1 : 1;
        WalkTo(_walker.X + (direction * distance));
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Pet != e.Previous.Pet)
        {
            Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current.Pet.Normalized()));
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_window is not null && UpdateFloor())
            {
                Place();
            }
        });

    private void OnForegroundChanged(object? sender, ForegroundInfo? info) =>
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_window is null || !_settings.Current.Pet.Visible)
            {
                return;
            }

            // PET-04: a fullscreen app on Pip's display hides it (the island's ISL-07 rule).
            var fullscreen = info is not null && info.Display == _floor.Display && VisibilityRules.IsFullscreen(info);
            if (fullscreen != _fullscreen)
            {
                _fullscreen = fullscreen;
                _logger.LogInformation("{Pet} {State}", Islet.Core.Branding.PetName, fullscreen ? "hidden for a fullscreen app" : "back");
                Apply(_settings.Current.Pet.Normalized());
                return;
            }

            if (_window.IsVisible)
            {
                WindowStyles.KeepTopmost(_window.Handle);
            }
        });

    private void Apply(PetSettings pet)
    {
        _ = _foreground.UseAsync(this, pet.Visible);
        if (!pet.Visible || _fullscreen)
        {
            StopIdle();
            _renderLoop.Stop(this);
            _window?.Hide();
            return;
        }

        _scale = pet.ScalePercent / 100.0;
        if (_window is not null && _character != pet.Character)
        {
            // Switching characters: a new window for the new visual, same spot on the floor.
            _renderLoop.Stop(this);
            _window.Close();
            _window = null;
        }

        if (_window is null)
        {
            _character = pet.Character;
            _window = new PetWindow(pet.Character == SpriteClips.Pip ? new PipVisual() : new SpriteVisual(pet.Character));
            _window.PointerPressed += (_, p) => OnPressed(p);
            _window.PointerDragged += (_, p) => OnDragged(p);
            _window.PointerReleased += (_, p) => OnReleased(p);
            _window.Pip.SetAccent(_island.Palette.Accent);
            if (UpdateFloor())
            {
                _walker.X = _floor.Left + ((_floor.Right - _floor.Left) * 0.78);
            }
            _logger.LogInformation("Pet {Character} created at {Scale}% on {Display}", pet.Character, pet.ScalePercent, _floor.Display);
        }

        _window.SetScale(_scale);
        _window.Opacity = pet.OpacityPercent / 100.0;
        Place();
        if (!_window.IsVisible)
        {
            _window.Show();
        }

        Wake();
    }

    /// <summary>Re-reads the floor for Pip's display (or the primary if it went away). True if it changed.</summary>
    private bool UpdateFloor()
    {
        if (PetWorld.Home(Displays.All(), _floor.Display) is not { } display)
        {
            return false;
        }

        var floor = PetWorld.FloorFor(display);
        if (floor == _floor)
        {
            return false;
        }

        if (floor.Display != _floor.Display && _floor.Display is not null)
        {
            _walker.X = (floor.Left + floor.Right) / 2;
        }

        _floor = floor;
        return true;
    }

    private void Place()
    {
        if (_window is null)
        {
            return;
        }

        _walker.X = _floor.Clamp(_walker.X, _window.Pip.HalfWidth * _scale);
        _window.PlaceGround(new Point(_walker.X, _floor.Y));
    }

    private void Wake()
    {
        if (_window?.IsVisible != true)
        {
            return;
        }

        StopIdle();
        _renderLoop.Start(this);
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
        Step((now - _lastIdleTick).TotalSeconds, idle: true);
        _lastIdleTick = now;
    }
}
