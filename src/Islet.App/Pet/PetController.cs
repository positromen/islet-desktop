using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Islet.App.Island;
using Islet.App.Motion;
using Islet.Core.Island;
using Islet.Core.Pet;
using Islet.Core.Settings;
using Islet.Platform.Displays;
using Islet.Platform.Input;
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
    private readonly MoodEngine _mood = new(TimeProvider.System);
    private readonly PetNeeds _needs = new();
    private readonly BehaviourPicker _picker;
    private PetBehaviour _behaviour = PetBehaviour.Idle;
    private double _behaviourLeft = 2;
    private double _senseLeft;
    private bool _asleep;
    private double _drowsyLeft;
    private bool _cursorNear;
    private TimeSpan _lastCursorPush = TimeSpan.FromMinutes(-1);
    private readonly PetPhysics _physics = new();
    private readonly DragTracker _drag = new();
    private PetActivity _activity = PetActivity.Standing;
    private Vector _grab;
    private bool _dragMoved;
    private double _landingLeft;
    private IReadOnlyList<PetFloor> _floors = [];
    private string? _reaction;
    private double _reactionLeft;
    private readonly SpeechBubbles _bubbles = new();
    private BubbleWindow? _bubble;
    private TimeSpan _lastCurious = TimeSpan.FromMinutes(-10);
    private bool _greeted;
    private PetMood? _shownMood = PetMood.Happy;
    private bool _dancing;
    private bool _hiding;
    private bool _findPending;
    private double _ringAge = RingSeconds;
    private readonly PettingDetector _petting = new();
    private TimeSpan _lastPetLine = TimeSpan.FromMinutes(-10);
    private TimeSpan _lastTap = TimeSpan.FromMinutes(-1);
    private TimeSpan _lastIdleLine = TimeSpan.FromMinutes(-10);
    private TimeSpan _asleepAt;

    /// <summary>Two taps closer than this are a double-click (the prototype's wiggle).</summary>
    private static readonly TimeSpan DoubleTap = TimeSpan.FromSeconds(0.4);
    private const double RingSeconds = 0.9;
    private bool _beatFlip;

    /// <summary>A press that moves less than this is a tap, not a drag (DIPs).</summary>
    private const double DragThreshold = 4;

    private readonly Power.PowerSaver _saver;

    public PetController(ISettingsService settings, RenderLoop renderLoop, IslandController island, ForegroundWatcher foreground, Power.PowerSaver saver, ILogger<PetController> logger)
    {
        _settings = settings;
        _saver = saver;
        _saver.Changed += (_, _) =>
        {
            if (_idle?.IsEnabled == true)
            {
                StartIdle();
            }
        };
        _renderLoop = renderLoop;
        _island = island;
        _foreground = foreground;
        _logger = logger;
        _pip = new PipAnimator(_random);
        _picker = new BehaviourPicker(_random);
    }

    /// <summary>The mood behind the face (PET-12).</summary>
    public PetMood Mood => _mood.Mood;

    public bool IsAsleep => _asleep;

    /// <summary>Reactions and the developer menu feed moods through here.</summary>
    public void Signal(PetSignal signal)
    {
        _mood.Push(signal);
        Sense();
    }

    public void Hold(PetSignal signal, bool on) => _mood.Hold(signal, on);

    /// <summary>Developer menu: shows a mood now, stopping whatever he's doing so the pose is visible.</summary>
    public void ForceMood(PetMood mood)
    {
        if (_asleep)
        {
            WakeUp();
        }

        _mood.Force(mood);
        _logger.LogInformation("Pet mood forced: {Mood}", mood);
        _shownMood = null;
        Sense(showFor: 6);
    }

    public bool IsShowing => _window?.IsVisible == true;

    public PipExpression Expression => _pip.Expression;

    /// <summary>True while a bubble's text types out (the sprite character plays its talking clip).</summary>
    public bool Talking { get; private set; }

    /// <summary>PET-10: says one of the lines for a moment ("tap", "agent-done", …) in a bubble.</summary>
    public void Say(string moment)
    {
        if (_window?.IsVisible != true)
        {
            return;
        }

        _bubbles.Say(BubbleLines.For(moment, _random));
        Wake();
    }

    // A line that belongs to the pose being shown, so it can't wait behind older ones.
    private void SayNow(string moment)
    {
        if (_window?.IsVisible != true)
        {
            return;
        }

        _bubbles.SayNow(BubbleLines.For(moment, _random));
        Wake();
    }

    /// <summary>Picks its own behaviours (PET-03); off while a script or the tray drives it.</summary>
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

    /// <summary>The pose on screen now (a reaction, or the activity's or mood's own), for the island's Shin tab.</summary>
    public string ShownClip => _reaction ?? SpriteClips.ClipFor(_pip.Expression, _activity);

    /// <summary>The character's id (shinchan, shinchan-classic, pip).</summary>
    public string Character => _character ?? SpriteClips.ShinChan;

    /// <summary>Shows a one-shot reaction pose (laugh, cry, victory, …) for a while; walking stops for it.</summary>
    public void React(string clip, double seconds = 2.5)
    {
        _reaction = clip;
        _reactionLeft = seconds;
        _walker.Stop();
        Wake();
    }

    /// <summary>PET-09: pops up next to the pointer on whichever display it's on, with a ring and a chirp.</summary>
    public void FindMe()
    {
        if (!_settings.Current.Pet.Visible)
        {
            // Shown by the settings change; the find happens once the window is up.
            _findPending = true;
            _settings.Update(s => s with { Pet = s.Pet with { Visible = true } });
            return;
        }

        DoFind();
    }

    /// <summary>PET-08: walks off toward the tray (right end of the taskbar), then hides.</summary>
    public void HideToTray()
    {
        if (_window?.IsVisible != true || _activity is not (PetActivity.Standing or PetActivity.Walking or PetActivity.Sitting or PetActivity.Napping))
        {
            _settings.Update(s => s with { Pet = s.Pet with { Visible = false } });
            return;
        }

        if (_asleep)
        {
            WakeUp();
        }

        _hiding = true;
        _reaction = null;
        _behaviour = PetBehaviour.Idle;
        _walker.Pace = 4;
        Say("bye");
        WalkTo(_floor.Right);
    }

    public void ShowPet()
    {
        _settings.Update(s => s with { Pet = s.Pet with { Visible = true } });
    }

    private void DoFind()
    {
        if (_window is null || _fullscreen || Displays.UnderCursor() is not { } display || UserInput.CursorPosition() is not { } pointer)
        {
            return;
        }

        if (_asleep)
        {
            WakeUp();
        }

        _hiding = false;
        _walker.Pace = 1;
        _walker.Stop();
        _physics.Stop();
        _activity = PetActivity.Standing;
        _floor = PetWorld.FloorFor(display);
        _walker.X = pointer.X / display.Scale;
        _behaviour = PetBehaviour.Idle;
        _behaviourLeft = 6;
        Place();
        WindowStyles.KeepTopmost(_window.Handle);
        _ringAge = 0;
        if (_settings.Current.Pet.Sounds)
        {
            System.Media.SystemSounds.Asterisk.Play();
        }

        _mood.Push(PetSignal.CursorNear);
        React("peek", 2);
        Say("found");
        _logger.LogInformation("Find My Pet on {Display}", display.DeviceName);
        Wake();
    }

    // PET-12: stroking back and forth over the pet.
    private void OnHovered(Point pointer)
    {
        // Pet v2: the pointer over him makes him love-struck, hearts and all, while it stays.
        if (!_asleep && _character != SpriteClips.Pip && _activity is PetActivity.Standing or PetActivity.Sitting && _reaction is null or "love")
        {
            React(PetPoses.Hover.Clip, PetPoses.Hover.Seconds);
        }

        if (_activity is not (PetActivity.Standing or PetActivity.Sitting or PetActivity.Napping) || !_petting.Feed(_clock.Elapsed, pointer.X))
        {
            return;
        }

        _mood.Push(PetSignal.Petted);
        _needs.Played(0.08);
        if (_asleep)
        {
            WakeUp();
        }

        Sense();
        if (_mood.Mood == PetMood.InLove && _clock.Elapsed - _lastPetLine > TimeSpan.FromMinutes(1))
        {
            _lastPetLine = _clock.Elapsed;
            React("flowers", 2.5);
            Say("petted");
        }
    }

    /// <summary>PET-13: dance while music plays (behaviours pause; each beat bounces and swaps the pose).</summary>
    public void Dance(bool on)
    {
        _dancing = on;
        if (on)
        {
            _walker.Stop();
            _behaviour = PetBehaviour.Idle;
        }

        Wake();
    }

    public void Beat()
    {
        if (DancesWithFrames)
        {
            // The new art has a real dance cycle (six frames); a beat just adds a little bounce.
            if (_dancing && !_asleep && _activity == PetActivity.Dancing)
            {
                _pip.Squash(0.07);
            }

            return;
        }

        if (!_dancing || _asleep || _activity is not (PetActivity.Standing or PetActivity.Talking) || (_reaction is not null && _reaction is not ("kamen" or "joyjump")))
        {
            return;
        }

        _beatFlip = !_beatFlip;
        _pip.Squash(0.09);
        React(_beatFlip ? "kamen" : "joyjump", 0.55);
    }

    /// <summary>The new Shin-chan dances through his own frames; the classic set and Pip swap poses on the beat.</summary>
    private bool DancesWithFrames => _character == SpriteClips.ShinChan;

    /// <summary>The sprout (Pip) pulses while an agent works.</summary>
    public bool SproutPulsing
    {
        get => _pip.SproutPulsing;
        set
        {
            if (_pip.SproutPulsing != value)
            {
                _pip.SproutPulsing = value;
                Wake();
            }
        }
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
        _bubble?.Close();
        _bubble = null;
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
                // The owner's favourite: he lands sitting down and stays put a moment before getting up.
                _activity = PetActivity.Standing;
                React("sit", 1.4);
            }
        }
        else if (_activity == PetActivity.Held)
        {
            // The pointer moves the window; nothing to integrate.
        }
        else if (_walker.Walking)
        {
            if (_walker.Tick(seconds, _floor, _window.Pip.HalfWidth * _scale, _scale) && _hiding)
            {
                // PET-08: reached the tray side; now actually hide.
                _hiding = false;
                _walker.Pace = 1;
                _settings.Update(s => s with { Pet = s.Pet with { Visible = false } });
            }
            else if (!_walker.Walking)
            {
                // Arrived: a short pause before the next choice.
                _behaviour = PetBehaviour.Idle;
                _behaviourLeft = 0.5 + (_random.NextDouble() * 1.5);
            }

            Place();
        }
        else if (idle && _activity is PetActivity.Standing or PetActivity.Sitting or PetActivity.Napping)
        {
            Live(seconds);
        }

        _senseLeft -= seconds;
        if (_senseLeft <= 0)
        {
            _senseLeft = 1;
            Sense();
        }

        if (_reactionLeft > 0)
        {
            _reactionLeft -= seconds;
            if (_reactionLeft <= 0)
            {
                _reaction = null;
            }
        }

        UpdateBubble(seconds);
        if (_ringAge < RingSeconds)
        {
            _ringAge += seconds;
            _window.SetRing(_ringAge < RingSeconds ? _ringAge / RingSeconds : null, _island.Palette.Accent);
        }

        var onGround = _activity is PetActivity.Standing or PetActivity.Walking or PetActivity.Talking or PetActivity.Sitting or PetActivity.Napping or PetActivity.Dancing;
        if (onGround)
        {
            _activity = _walker.Walking ? PetActivity.Walking
                : Talking ? PetActivity.Talking
                : _asleep || _reaction is not null ? PetActivity.Standing
                : _dancing && DancesWithFrames ? PetActivity.Dancing
                : _behaviour == PetBehaviour.Sit ? PetActivity.Sitting
                : _behaviour == PetBehaviour.Nap ? PetActivity.Napping
                : PetActivity.Standing;
        }

        _pip.Walking = _walker.Walking && onGround;
        _pip.Facing = _walker.Facing;
        var busy = _pip.Tick(seconds) || !onGround || Talking || _ringAge < RingSeconds;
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
        _behaviour = PetBehaviour.Idle;
        _dragMoved = false;
        if (_asleep)
        {
            WakeUp();
        }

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
            _mood.Push(PetSignal.Shaken);
            Sense();
            Say("shaken");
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
            var now = _clock.Elapsed;
            var doubled = now - _lastTap < DoubleTap;
            _lastTap = doubled ? TimeSpan.FromMinutes(-1) : now;
            Tapped(doubled);
            return;
        }

        var (vx, vy) = _drag.ReleaseVelocity(_clock.Elapsed);
        var ground = _window.GroundPoint;
        _floors = [.. Displays.All().Select(PetWorld.FloorFor)];
        _physics.Throw(ground.X, ground.Y, vx, vy);
        _activity = PetActivity.Falling;
        Wake();
    }

    // A tap: a little hop and one of six poses with its line; a second tap close behind is a
    // double-click, the wiggle. Pip keeps its laugh.
    private void Tapped(bool doubled)
    {
        _activity = PetActivity.Standing;
        _needs.Played();
        _mood.Push(PetSignal.TaskCompleted);
        _pip.Squash(0.15);
        var tap = _character == SpriteClips.Pip ? new PetReaction("laugh", "tap", 1.6)
            : doubled ? PetPoses.DoubleClick
            : PetPoses.Clicks[_random.Next(PetPoses.Clicks.Count)];
        React(tap.Clip, tap.Seconds);
        SayNow(tap.Moment ?? "tap");
    }

    /// <summary>Developer menu: a click or double-click without the pointer.</summary>
    public void FakeTap(bool doubled)
    {
        if (_asleep)
        {
            WakeUp();
        }

        Tapped(doubled);
    }

    /// <summary>Developer menu: falls asleep now, or wakes up.</summary>
    public void FakeSleep(bool asleep)
    {
        if (asleep && !_asleep)
        {
            FallAsleep();
        }
        else if (!asleep && _asleep)
        {
            WakeUp();
        }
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
            if (speed > 900 && _pip.Expression != PipExpression.Dizzy)
            {
                Say("landed");
            }
            _activity = PetActivity.Landing;
            _landingLeft = 0.5;
            _behaviour = PetBehaviour.Idle;
            _behaviourLeft = 2 + (_random.NextDouble() * 3);
            Place();
        }
    }

    private PetFloor FloorUnder(double x) =>
        _floors.FirstOrDefault(f => x >= f.Left && x < f.Right) is { Display: not null } hit
            ? hit
            : _floors.MinBy(f => Math.Min(Math.Abs(x - f.Left), Math.Abs(x - f.Right)));

    // PET-10: the bubble follows the pet's head and stays inside the work area.
    private void UpdateBubble(double seconds)
    {
        if (_window is null || !_bubbles.Tick(seconds) || _bubbles.Current is not { } frame)
        {
            Talking = false;
            _bubble?.Hide();
            return;
        }

        Talking = frame.Typing;
        _bubble ??= new BubbleWindow();
        var ground = _window.GroundPoint;
        var headTop = ground.Y - (_window.Pip.StandingHeight * _scale);
        var area = Displays.All().FirstOrDefault(d => d.DeviceName == _floor.Display) is { } display
            ? (Left: display.WorkArea.Left / display.Scale, Top: display.WorkArea.Top / display.Scale, Right: display.WorkArea.Right / display.Scale)
            : (Left: _floor.Left, Top: 0.0, Right: _floor.Right);
        var below = headTop - 60 < area.Top;
        var size = _bubble.Show(frame, below);
        var (left, top, tail, _) = BubbleLayout.Place(ground.X, headTop, ground.Y, size.Width, size.Height, area.Left, area.Top, area.Right);
        _bubble.PlaceAt(left, top, tail);
    }

    // PET-03: when the current behaviour runs out, the picker chooses the next one.
    private void Live(double seconds)
    {
        if (!Wandering || _asleep || _dancing || _hiding || _reaction is not null)
        {
            return;
        }

        _needs.Tick(seconds, _behaviour);
        _behaviourLeft -= seconds;
        if (_behaviourLeft > 0)
        {
            return;
        }

        var (next, duration) = _picker.Next(_mood.Mood, _needs, _cursorNear);
        _behaviour = next;
        _behaviourLeft = duration.TotalSeconds;
        _logger.LogDebug("Pet behaviour {Behaviour} for {Seconds:0} s ({Mood})", next, duration.TotalSeconds, _mood.Mood);
        switch (next)
        {
            case PetBehaviour.Wander:
                Wander();
                break;
            case PetBehaviour.LookAtCursor:
                if (UserInput.CursorPosition() is { } p && Displays.All().FirstOrDefault(d => d.DeviceName == _floor.Display) is { } display)
                {
                    _walker.Face(p.X / display.Scale > _walker.X ? 1 : -1);
                }

                React("lookback", duration.TotalSeconds);
                break;
            case PetBehaviour.Idle when _character != SpriteClips.Pip && _random.NextDouble() < 0.4:
                IdlePose();
                break;
            default:
                break;
        }
    }

    // Pet v2: a standing moment becomes one of the prototype's idle poses; a line at most every 2 min.
    private void IdlePose()
    {
        var pose = PetPoses.IdlePoses[_random.Next(PetPoses.IdlePoses.Count)];
        React(pose.Clip, pose.Seconds);
        if (pose.Moment is { } moment && _clock.Elapsed - _lastIdleLine > TimeSpan.FromMinutes(2))
        {
            _lastIdleLine = _clock.Elapsed;
            Say(moment);
        }
    }

    // About once a second: idle time (PET-28), cursor nearby (PET-12 Curious), mood → face.
    private void Sense(double? showFor = null)
    {
        if (_window is null)
        {
            return;
        }

        var pet = _settings.Current.Pet.Normalized();
        var idleFor = UserInput.IdleFor();
        _mood.Hold(PetSignal.UserIdle, idleFor > TimeSpan.FromMinutes(1));
        if (!_asleep && idleFor >= TimeSpan.FromMinutes(pet.SleepAfterMinutes) && _activity is PetActivity.Standing or PetActivity.Sitting or PetActivity.Napping)
        {
            FallAsleep();
        }
        else if (_asleep && idleFor < TimeSpan.FromSeconds(2))
        {
            WakeUp();
        }

        if (UserInput.CursorPosition() is { } p && Displays.All().FirstOrDefault(d => d.DeviceName == _floor.Display) is { } display)
        {
            var dx = (p.X / display.Scale) - _walker.X;
            var dy = (p.Y / display.Scale) - (_floor.Y - (40 * _scale));
            var near = Math.Sqrt((dx * dx) + (dy * dy)) < 220 * _scale;
            if (near && !_cursorNear && _clock.Elapsed - _lastCursorPush > TimeSpan.FromSeconds(20) && !_asleep)
            {
                _lastCursorPush = _clock.Elapsed;
                _mood.Push(PetSignal.CursorNear);
                if (_clock.Elapsed - _lastCurious > TimeSpan.FromMinutes(3))
                {
                    _lastCurious = _clock.Elapsed;
                    Say("curious");
                }
            }

            _cursorNear = near;
            _pip.Look = (Math.Clamp(dx / 300, -1, 1) * _walker.Facing, Math.Clamp(dy / 300, -1, 1));
        }

        var mood = _mood.Tick();
        if (_asleep)
        {
            _drowsyLeft -= 1;
            _needs.Sleep(1);
            _pip.SetExpression(_drowsyLeft > 0 ? PipExpression.Sleepy : PipExpression.Asleep);

            // Pet v2: yawn, nap, nod off, then the sound-asleep pose (its Z's) that the Asleep face shows.
            var stage = PetPoses.SleepStage((_clock.Elapsed - _asleepAt).TotalSeconds);
            _reaction = stage == "sleep" ? null : stage;
            _reactionLeft = _reaction is null ? 0 : 2;
            return;
        }

        var expression = BehaviourPicker.ExpressionFor(mood);
        _pip.SetExpression(expression);

        // A new mood is shown, not just felt: walking, sitting and napping have their own art, so
        // he stops and wears the mood's pose for a moment (never mid-air, while dancing or hiding).
        if (mood != _shownMood)
        {
            _shownMood = mood;
            if (mood != PetMood.Happy && !_dancing && !_hiding && _activity is PetActivity.Standing or PetActivity.Walking or PetActivity.Sitting or PetActivity.Napping)
            {
                _behaviour = PetBehaviour.Idle;
                _logger.LogDebug("Pet shows mood {Mood}", mood);
                React(SpriteClips.ClipFor(expression, PetActivity.Standing), showFor ?? 3);
            }
        }
    }

    private void FallAsleep()
    {
        _asleep = true;
        _asleepAt = _clock.Elapsed;
        _drowsyLeft = 3;
        _walker.Stop();
        _reaction = null;
        _behaviour = PetBehaviour.Idle;
        _logger.LogInformation("Pet fell asleep");
        Say("sleepy");
        Wake();
    }

    private void WakeUp()
    {
        _asleep = false;
        _behaviourLeft = 3;
        _pip.SetExpression(BehaviourPicker.ExpressionFor(_mood.Tick()));
        React(PetPoses.Woken.Clip, PetPoses.Woken.Seconds);
        Say(PetPoses.Woken.Moment!);
        _logger.LogInformation("Pet woke up");
    }

    // Wander: a stroll to a random spot, away from a nearby edge.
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

            // Above the taskbar, but never above the shell's own popups (tray overflow, Start, flyouts)
            // or Islet's own windows (the snip overlay must cover him, the clipboard history too).
            if (_window.IsVisible && !ShellFlyouts.IsFlyout(info?.ClassName) && info is not { IsOwnWindow: true })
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
            _bubbles.Clear();
            _bubble?.Hide();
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
            _window.Hovered += (_, p) => OnHovered(p);
            _window.HoverEnded += (_, _) => _petting.Reset();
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
        var greet = !_window.IsVisible && _character is not null && !_greeted;
        if (!_window.IsVisible)
        {
            _window.Show();
        }

        Wake();
        if (_findPending)
        {
            _findPending = false;
            DoFind();
            greet = false;
        }

        if (greet)
        {
            // A hello when the pet first appears this session.
            _greeted = true;
            Say("hello");
        }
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
        var fps = (_pip.Expression == PipExpression.Asleep ? AsleepFps : AwakeIdleFps) * (_saver.Active ? Islet.Core.Power.PowerSaverPolicy.PetPace : 1);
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
