using System.Windows;
using System.Windows.Threading;
using Islet.App.Island;
using Islet.App.Motion;
using Islet.Core.Music;
using Islet.Core.Signals;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging;

namespace Islet.App.Music;

/// <summary>
/// MUS-07 / MUS-19: subscribes to the audio bands only while music plays, an island is on screen
/// and battery saver is off. Unsubscribing stops the capture producer at once (≤2 s budget).
/// </summary>
public sealed class VisualizerController(ISignalBus bus, MusicService music, IslandController island, LoopbackBandsProducer producer, ILogger<VisualizerController> logger) : IDisposable
{
    private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(150);

    private IDisposable? _registration;
    private SignalSubscription<AudioBands>? _subscription;
    private DispatcherTimer? _decay;
    private float[] _shown = new float[BandAnalyzer.Bands];
    private DateTime _lastFrame;

    public bool IsRunning => _subscription is not null;

    public void Start()
    {
        _registration = bus.RegisterProducer(producer);
        music.Changed += OnChanged;
        island.ShowingChanged += OnChanged;
        PowerInfo.EnergySaverChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(Evaluate);
        _decay = UiTimers.Create(TimeSpan.FromMilliseconds(50), (_, _) => DecayIfStale(), Application.Current.Dispatcher);
        Evaluate();
    }

    public void Dispose()
    {
        music.Changed -= OnChanged;
        island.ShowingChanged -= OnChanged;
        _subscription?.Dispose();
        _subscription = null;
        _registration?.Dispose();
    }

    private void OnChanged(object? sender, EventArgs e) => Evaluate();

    private void Evaluate()
    {
        var want = music.Current?.IsPlaying == true && island.IsShowing && island.MusicEnabled && !PowerInfo.EnergySaverOn;
        if (want && _subscription is null)
        {
            _subscription = bus.Subscribe<AudioBands>(new SignalSubscriptionOptions(Capacity: 4));
            _ = PumpAsync(_subscription);
            UiTimers.Start(_decay!);
            logger.LogDebug("Visualizer on");
        }
        else if (!want && _subscription is not null)
        {
            StopSubscription();
            logger.LogDebug("Visualizer off");
        }
    }

    private async Task PumpAsync(SignalSubscription<AudioBands> subscription)
    {
        // Started on the UI thread, so each frame resumes there.
        await foreach (var frame in subscription.Reader.ReadAllAsync())
        {
            _lastFrame = DateTime.UtcNow;
            _shown = frame.Levels;
            island.SetBars(_shown);
        }
    }

    // Loopback delivers nothing during silence; let the bars fall instead of freezing.
    private void DecayIfStale()
    {
        if (DateTime.UtcNow - _lastFrame < Stale)
        {
            return;
        }

        var any = false;
        for (var i = 0; i < _shown.Length; i++)
        {
            _shown[i] = Math.Max(0, _shown[i] - 0.12f);
            any |= _shown[i] > 0;
        }

        island.SetBars(_shown);
        if (!any && _subscription is null)
        {
            UiTimers.Stop(_decay!);
        }
    }

    private void StopSubscription()
    {
        _subscription?.Dispose();
        _subscription = null;
        if (_decay is not null)
        {
            UiTimers.Stop(_decay);
        }

        _shown = new float[BandAnalyzer.Bands];
        island.SetBars(null);
    }
}
