using System.Windows.Media;
using System.Windows.Threading;

namespace Islet.App.Motion;

/// <summary>Something that animates per frame. Return false from <see cref="Tick"/> when it has settled.</summary>
public interface IAnimated
{
    bool Tick(double seconds);
}

/// <summary>
/// The only place that touches CompositionTarget.Rendering. It's attached only while something
/// animates, so an idle island costs zero render callbacks (ISL-09, SPEC §3.5). UI thread only.
/// </summary>
public sealed class RenderLoop
{
    private readonly List<IAnimated> _active = [];
    private TimeSpan _lastFrame;
    private bool _attached;
    private double _fps;

    /// <summary>Frames per second, smoothed; 0 when idle.</summary>
    public double Fps => _attached ? _fps : 0;

    public long TotalCallbacks { get; private set; }

    /// <summary>PLT-20: the most frames per second animations get (0 = the display's rate).</summary>
    public double FrameCap { get; set; }

    public int ActiveAnimations => _active.Count;

    public void Start(IAnimated animated)
    {
        if (!_active.Contains(animated))
        {
            _active.Add(animated);
        }

        if (!_attached)
        {
            _attached = true;
            _lastFrame = TimeSpan.Zero;
            _fps = 0;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    public void Stop(IAnimated animated)
    {
        _active.Remove(animated);
        DetachIfIdle();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        // Rendering can fire more than once per frame; RenderingTime tells the frames apart.
        var now = e is RenderingEventArgs r ? r.RenderingTime : TimeSpan.FromTicks(Environment.TickCount64 * TimeSpan.TicksPerMillisecond);
        if (now == _lastFrame)
        {
            return;
        }

        // Within 10% of the cap's frame time counts as due, so a 60 Hz display gets every other frame.
        if (FrameCap > 0 && _lastFrame != TimeSpan.Zero && (now - _lastFrame).TotalSeconds < 0.9 / FrameCap)
        {
            return;
        }

        var seconds = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : (now - _lastFrame).TotalSeconds;
        _lastFrame = now;
        TotalCallbacks++;
        if (seconds > 0)
        {
            _fps = _fps == 0 ? 1 / seconds : (_fps * 0.9) + (0.1 / seconds);
        }

        for (var i = _active.Count - 1; i >= 0; i--)
        {
            if (!_active[i].Tick(seconds))
            {
                _active.RemoveAt(i);
            }
        }

        DetachIfIdle();
    }

    private void DetachIfIdle()
    {
        if (_attached && _active.Count == 0)
        {
            CompositionTarget.Rendering -= OnRendering;
            _attached = false;
        }
    }
}

/// <summary>Counts the app's own UI timers for the HUD ("timers").</summary>
public static class UiTimers
{
    private static int _running;

    public static int Running => _running;

    public static DispatcherTimer Create(TimeSpan interval, EventHandler tick, Dispatcher dispatcher)
    {
        var timer = new DispatcherTimer(interval, DispatcherPriority.Background, tick, dispatcher);
        timer.Stop();
        return timer;
    }

    public static void Start(DispatcherTimer timer)
    {
        if (!timer.IsEnabled)
        {
            timer.Start();
            Interlocked.Increment(ref _running);
        }
    }

    public static void Stop(DispatcherTimer timer)
    {
        if (timer.IsEnabled)
        {
            timer.Stop();
            Interlocked.Decrement(ref _running);
        }
    }
}
