using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Islet.App.Hosting;
using Islet.App.Motion;
using Islet.Core.Signals;
using Islet.Platform.Windows;

namespace Islet.App.Developer;

/// <summary>
/// Developer HUD (DEBUG, Ctrl+Alt+Shift+D): fps, render callbacks, timers, producers, memory,
/// GC counts. Refreshes once a second while visible.
/// </summary>
public partial class HudWindow : Window
{
    private readonly ISignalBus _bus;
    private readonly AppInfo _info;
    private readonly RenderLoop _renderLoop;
    private readonly DispatcherTimer _timer;

    public HudWindow(ISignalBus bus, AppInfo info, RenderLoop renderLoop)
    {
        _bus = bus;
        _info = info;
        _renderLoop = renderLoop;
        InitializeComponent();
        _timer = UiTimers.Create(TimeSpan.FromSeconds(1), (_, _) => Refresh(), Dispatcher);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                UiTimers.Start(_timer);
                Refresh();
            }
            else
            {
                UiTimers.Stop(_timer);
            }
        };
        Closed += (_, _) => UiTimers.Stop(_timer);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(new WindowInteropHelper(this).Handle, clickThrough: true);
    }

    private void Refresh()
    {
        var c = CultureInfo.InvariantCulture;
        var producers = _bus.ActiveProducers;
        (string Label, string Value)[] rows =
        [
            ("fps", _renderLoop.Fps > 0 ? _renderLoop.Fps.ToString("0", c) : "idle"),
            ("animations", _renderLoop.ActiveAnimations.ToString(c)),
            ("render callbacks", _renderLoop.TotalCallbacks.ToString(c)),
            ("timers", UiTimers.Running.ToString(c)),
            ("producers", producers.Count == 0 ? "none" : string.Join(", ", producers)),
            ("working set", string.Create(c, $"{Environment.WorkingSet / (1024.0 * 1024):0.0} MB")),
            ("managed heap", string.Create(c, $"{GC.GetTotalMemory(false) / (1024.0 * 1024):0.0} MB")),
            ("GC 0 / 1 / 2", string.Create(c, $"{GC.CollectionCount(0)} / {GC.CollectionCount(1)} / {GC.CollectionCount(2)}")),
            ("uptime", _info.Uptime.ToString(@"hh\:mm\:ss", c)),
            ("safe mode", _info.SafeMode ? "on" : "off"),
        ];
        Labels.Text = string.Join(Environment.NewLine, rows.Select(r => r.Label));
        Values.Text = string.Join(Environment.NewLine, rows.Select(r => r.Value));
    }
}
