using System.Windows;
using System.Windows.Threading;
using Islet.App.Agents;
using Islet.App.Motion;
using Islet.App.Music;
using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Controls;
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
public sealed class PetReactions(PetController pet, MusicService music, ISignalBus bus, IActivityEngine activities, AgentHub agents, ISettingsService settings, Islet.Platform.Input.KeyboardActivity keyboard, Islet.App.SystemStatus.SystemSampler sampler, DecisionBroker decisions, Islet.App.Controls.AudioControls audio, Islet.App.Island.IslandController island, ILogger<PetReactions> logger) : IDisposable
{
    private string? _track;
    private bool _loud;
    private bool _peeking;
    private TimeSpan _lastWave = TimeSpan.FromMinutes(-10);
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
        decisions.Decided += OnDecided;
        audio.Changed += OnAudioChanged;
        island.StateChanged += OnIslandStateChanged;
        _loud = IsLoud(audio.State);
        ApplyTyping(settings.Current.Pet.Normalized());
        OnBattery();
        OnMusicChanged(null, EventArgs.Empty);
    }

    // Pet v2: approved = victory, denied = sorry.
    private void OnDecided(object? sender, string outcome)
    {
        if (PetPoses.ForDecision(outcome) is { } reaction)
        {
            Show(reaction);
        }
    }

    // Pet v2: the volume reaching 100% makes him dizzy (once per trip up there).
    private void OnAudioChanged(object? sender, EndpointState state)
    {
        var loud = IsLoud(state);
        if (loud && !_loud)
        {
            Show(PetPoses.LoudVolume);
        }

        _loud = loud;
    }

    private static bool IsLoud(EndpointState state) => state.Volume >= 0.995f && !state.Muted;

    // Pet v2: he waves when an island peeks open, at most every 30 s.
    private void OnIslandStateChanged(object? sender, EventArgs e)
    {
        var peeking = island.IsPeeking;
        if (peeking && !_peeking && _clock.Elapsed - _lastWave > TimeSpan.FromSeconds(30))
        {
            _lastWave = _clock.Elapsed;
            Show(PetPoses.IslandPeek);
        }

        _peeking = peeking;
    }

    /// <summary>Developer menu: shows what an event would (agent, decision, track, volume, peek).</summary>
    public void Fake(PetReaction reaction) => Show(reaction);

    private void Show(PetReaction reaction)
    {
        pet.React(reaction.Clip, reaction.Seconds);
        if (reaction.Moment is { } moment)
        {
            pet.Say(moment);
        }
    }

    public void Dispose()
    {
        music.Changed -= OnMusicChanged;
        activities.Changed -= OnActivitiesChanged;
        agents.EventApplied -= OnAgentEvent;
        settings.Changed -= OnSettingsChanged;
        sampler.Sampled -= OnSystemSample;
        decisions.Decided -= OnDecided;
        audio.Changed -= OnAudioChanged;
        island.StateChanged -= OnIslandStateChanged;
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

        // Pet v2: a new track while the music plays gets an excited look before the dance goes on.
        var track = music.Current is { Track: var t } ? $"{t.Title}|{t.Artist}" : null;
        if (playing && _playing && track is not null && _track is not null && track != _track)
        {
            Show(PetPoses.NewTrack);
        }

        if (track is not null)
        {
            _track = track;
        }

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

            // Pet v2: "Aww, no music", once it has stayed paused a moment (skipping a track
            // pauses some players for an instant).
            var paused = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1.5) };
            paused.Tick += (_, _) =>
            {
                paused.Stop();
                if (!_playing && music.Current is not null)
                {
                    Show(PetPoses.MusicPaused);
                }
            };
            paused.Start();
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
        Show(PetPoses.Hot);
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
        Show(PetPoses.ForBattery(moment, now.Percent));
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
            Show(PetPoses.Hot);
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
            Show(reaction);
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
        if (e.Name == "Stop")
        {
            pet.Signal(PetSignal.AgentSuccess);
        }

        if (PetPoses.ForAgent(e.Name, e.ToolName, e.NotificationType, e.IsInterrupt) is { } reaction)
        {
            Show(reaction);
        }
    });
}
