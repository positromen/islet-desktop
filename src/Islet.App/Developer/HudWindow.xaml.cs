using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Islet.App.Hosting;
using Islet.Core.Signals;
using Islet.Platform.Windows;

namespace Islet.App.Developer;

/// <summary>
/// Developer HUD stub: working set, GC counts, active producers and uptime, refreshed once a second
/// while visible. fps and timers arrive with the render loop in M1; the Ctrl+Alt+Shift+D hotkey
/// arrives with the HookThread in M1.
/// </summary>
public partial class HudWindow : Window
{
    private readonly ISignalBus _bus;
    private readonly AppInfo _info;
    private readonly DispatcherTimer _timer;

    public HudWindow(ISignalBus bus, AppInfo info)
    {
        _bus = bus;
        _info = info;
        InitializeComponent();
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher);
        _timer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Refresh();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };
        Closed += (_, _) => _timer.Stop();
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
            ("fps", "— (render loop in M1)"),
            ("working set", string.Create(c, $"{Environment.WorkingSet / (1024.0 * 1024):0.0} MB")),
            ("managed heap", string.Create(c, $"{GC.GetTotalMemory(false) / (1024.0 * 1024):0.0} MB")),
            ("GC 0 / 1 / 2", string.Create(c, $"{GC.CollectionCount(0)} / {GC.CollectionCount(1)} / {GC.CollectionCount(2)}")),
            ("producers", producers.Count == 0 ? "none" : string.Join(", ", producers)),
            ("uptime", _info.Uptime.ToString(@"hh\:mm\:ss", c)),
            ("safe mode", _info.SafeMode ? "on" : "off"),
        ];
        Labels.Text = string.Join(Environment.NewLine, rows.Select(r => r.Label));
        Values.Text = string.Join(Environment.NewLine, rows.Select(r => r.Value));
    }
}
