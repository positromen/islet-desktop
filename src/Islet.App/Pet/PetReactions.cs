using System.Windows;
using System.Windows.Threading;
using Islet.App.Agents;
using Islet.App.Motion;
using Islet.App.Music;
using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Music;
using Islet.Core.Pet;
using Islet.Core.Settings;
using Islet.Core.Signals;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging;

namespace Islet.App.Pet;

/// <summary>
/// PET-13/14/15/27: what happens around the pet, turned into moods, poses and bubbles. Music →
/// dancing on the beat; battery → low, charging, full; CPU hot for 30 s → sweat; a new activity →
/// a look up; Claude Code done / error / needs you → celebrate / cry / wave; agents working → the
/// sprout pulses and the mood turns focused. Everything is event-driven except a 5 s CPU sample
/// while the pet shows.
/// </summary>
public sealed class PetReactions(PetController pet, MusicService music, ISignalBus bus, IActivityEngine activities, AgentHub agents, ISettingsService settings, Islet.Platform.Input.KeyboardActivity keyboard, Islet.App.SystemStatus.SystemSampler sampler, ILogger<PetReactions> logger) : IDisposable
{
    private readonly BeatDetector _beats = new();
    private readonly HeatTracker _heat = new();
    private readonly HashSet<string> _working = [];
    private readonly TypingRate _typing = new();
    private bool _typingOn;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private SignalSubscription<AudioBands>? _bands;
    private DispatcherTimer? _cpu;
    private BatteryReading? _battery;
    private string? _activityOwner;
    private bool _playing;
    private TimeSpan _lastMusicLine = TimeSpan.FromMinutes(-10);

    public void Start()
    {
        music.Changed += OnMusicChanged;
        activities.Changed += OnActivitiesChanged;
        agents.EventApplied += OnAgentEvent;
        SystemLoad.BatteryChanged += (_, _) => Ui(OnBattery);
        _cpu = UiTimers.Create(TimeSpan.FromSeconds(5), (_, _) => SampleCpu(), Application.Current.Dispatcher);
        UiTimers.Start(_cpu);
        settings.Changed += OnSettingsChanged;
        sampler.Sampled += OnSystemSample;
        ApplyTyping(settings.Current.Pet.Normalized());
        OnBattery();
        OnMusicChanged(null, EventArgs.Empty);
    }

    public void Dispose()
    {
        music.Changed -= OnMusicChanged;
        activities.Changed -= OnActivitiesChanged;
        agents.EventApplied -= OnAgentEvent;
        settings.Changed -= OnSettingsChanged;
        sampler.Sampled -= OnSystemSample;
        sampler.Demand(SamplerOwner, null);
        if (_cpu is not null)
        {
            UiTimers.Stop(_cpu);
        }

        _bands?.Dispose();
        _bands = null;
    }

    private static void Ui(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);

    // PET-13: dance while music plays; beats come from the visualizer's bands.
    private void OnMusicChanged(object? sender, EventArgs e) => Ui(() =>
    {
        var playing = music.Current?.IsPlaying == true;
        if (playing == _playing)
        {
            return;
        }

        _playing = playing;
        pet.Dance(playing);
        if (playing)
        {
            pet.Signal(PetSignal.MusicStarted);
            if (_clock.Elapsed - _lastMusicLine > TimeSpan.FromMinutes(5))
            {
                _lastMusicLine = _clock.Elapsed;
                pet.Say("music");
            }

            _bands = bus.Subscribe<AudioBands>(new SignalSubscriptionOptions(Capacity: 4));
            _ = PumpAsync(_bands);
        }
        else
        {
            _bands?.Dispose();
            _bands = null;
        }
    });

    private async Task PumpAsync(SignalSubscription<AudioBands> subscription)
    {
        // Started on the UI thread, so each frame resumes there.
        await foreach (var frame in subscription.Reader.ReadAllAsync())
        {
            if (_beats.Feed(_clock.Elapsed.TotalSeconds, frame.Levels))
            {
                pet.Beat();
            }
        }
    }

    /// <summary>Developer menu: pretends the battery reads this (the real reading returns with the next change).</summary>
    public void FakeBattery(BatteryReading reading) => OnBattery(reading);

    /// <summary>Developer menu: pretends the CPU has been hot for 30 s.</summary>
    public void FakeHot()
    {
        pet.Hold(PetSignal.HighCpu, true);
        pet.Say("hot");
        pet.React("panic", 3);
    }

    // PET-16: the typing counter runs only while the owner's switch is on and the pet shows.
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Pet != e.Previous.Pet)
        {
            Ui(() => ApplyTyping(e.Current.Pet.Normalized()));
        }
    }

    private void ApplyTyping(PetSettings current)
    {
        var on = current.TypingRateEnabled && current.Visible;
        if (on == _typingOn)
        {
            return;
        }

        _typingOn = on;
        _ = keyboard.SetEnabledAsync(on);
        if (!on)
        {
            pet.Hold(PetSignal.Typing, false);
        }
    }

    // PET-14
    private void OnBattery() => OnBattery(SystemLoad.Battery());

    private void OnBattery(BatteryReading? reading)
    {
        if (reading is not { } now)
        {
            return;
        }

        var moment = BatteryReactions.For(_battery, now);
        _battery = now;
        pet.Hold(PetSignal.LowBattery, BatteryReactions.IsLow(now));
        if (moment is null)
        {
            return;
        }

        logger.LogInformation("Pet battery moment {Moment} at {Percent}%", moment, now.Percent);
        pet.Say(moment);
        switch (moment)
        {
            case "charging":
                pet.React("victory", 2.5);
                break;
            case "battery-full":
                pet.React("joyjump", 2.5);
                break;
            default:
                pet.React("drowsy", 3);
                break;
        }
    }

    private const string SamplerOwner = "pet";

    // Every 5 s: the typing rate, and the shared sampler's demand follows whether the pet shows (PET-15).
    private void SampleCpu()
    {
        sampler.Demand(SamplerOwner, pet.IsShowing ? TimeSpan.FromSeconds(5) : null);
        if (pet.IsShowing && _typingOn)
        {
            pet.Hold(PetSignal.Typing, TypingRate.IsTyping(_typing.Feed(_clock.Elapsed, keyboard.Events)));
        }
    }

    // PET-15: CPU at 85% or more for 30 s makes the pet hot, from the same samples the Status mode uses.
    private void OnSystemSample(object? sender, Islet.Core.SystemStatus.SystemSample sample)
    {
        if (!pet.IsShowing)
        {
            return;
        }

        var percent = sample.CpuPercent;
        if (!_heat.Feed(_clock.Elapsed, percent))
        {
            return;
        }

        pet.Hold(PetSignal.HighCpu, _heat.Hot);
        if (_heat.Hot)
        {
            logger.LogInformation("Pet is hot: CPU {Percent:0}% for 30 s", percent);
            pet.Say("hot");
            pet.React("panic", 3);
        }
    }

    // PET-27: a new activity owning the island gets a look up (agent and music items have their own reactions).
    private void OnActivitiesChanged(object? sender, ActivitySnapshot snapshot) => Ui(() =>
    {
        // Keyed by id and title: the headphone or USB item can be replaced in place (connect, then disconnect).
        var owner = snapshot.Owner;
        var key = owner is null ? null : $"{owner.Id}|{owner.Title}";
        if (key == _activityOwner)
        {
            return;
        }

        _activityOwner = key;
        if (owner is not null && PetActivityReactions.For(owner.Id, owner.Source, owner.Title) is { } reaction)
        {
            pet.React(reaction.Clip, reaction.Seconds);
            if (reaction.Moment is { } moment)
            {
                pet.Say(moment);
            }
        }
    });

    private void OnAgentEvent(object? sender, (AgentEvent Event, AgentSession? Session) applied) => Ui(() =>
    {
        var (e, session) = applied;
        if (session is { State: AgentState.Working })
        {
            _working.Add(e.SessionId);
        }
        else
        {
            _working.Remove(e.SessionId);
        }

        pet.Hold(PetSignal.AgentWorking, _working.Count > 0);
        pet.SproutPulsing = _working.Count > 0;
        switch (e.Name)
        {
            case "Stop":
                pet.Signal(PetSignal.AgentSuccess);
                pet.React("victory", 3);
                pet.Say("agent-done");
                break;
            case "StopFailure":
                pet.React("cry", 3);
                pet.Say("agent-error");
                break;
            case "PermissionRequest":
            case "Notification" when e.NotificationType is "permission_prompt" or "idle_prompt":
                pet.React("peek", 2.5);
                pet.Say("agent-input");
                break;
            default:
                break;
        }
    });
}
