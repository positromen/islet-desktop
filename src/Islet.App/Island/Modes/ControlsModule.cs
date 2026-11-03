using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Islet.App.Controls;
using Islet.App.Themes;
using Islet.Core.Controls;
using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>CTL-13: the Command center mode — quick toggles, volume, brightness, the mixer and devices.</summary>
public sealed class ControlsModule : IIslandModule, IIslandModuleUpdates, IDisposable
{
    private readonly ControlsServices _services;

    public ControlsModule(ControlsServices services)
    {
        _services = services;
        _services.Audio.Changed += OnChanged;
        _services.Connectivity.Changed += OnChanged;
    }

    public event EventHandler? Updated;

    public string Id => "controls";

    public string Title => "Controls";

    public string Glyph => "";

    public int Order => 3;

    public double ExpandedHeight => 300;

    public string PeekSummary
    {
        get
        {
            var audio = _services.Audio.State;
            var volume = audio.Volume is { } v ? (audio.Muted ? "Muted" : $"Volume {(int)Math.Round(v * 100)}%") : "No speakers";
            return $"{volume} · {Connectivity.Describe(_services.Connectivity.Network)}";
        }
    }

    public object CreateExpandedView() => new ControlsView(_services);

    public void Activate()
    {
        // The view starts its readers when it's on screen.
    }

    public void Deactivate()
    {
        // Nothing runs while the view is gone.
    }

    public void Dispose()
    {
        _services.Audio.Changed -= OnChanged;
        _services.Connectivity.Changed -= OnChanged;
    }

    private void OnChanged<T>(object? sender, T e) => Updated?.Invoke(this, EventArgs.Empty);
}

/// <summary>The Controls services the view needs, in one parameter.</summary>
public sealed record ControlsServices(AudioControls Audio, BrightnessControls Brightness, PowerControls Power, ConnectivityControls Connectivity, DeviceControls Devices);

/// <summary>
/// CTL-13 layout (DESIGN.md §4.3): a row of toggle tiles, volume and brightness sliders, a status
/// line, and Apps / Devices pages that swap in place. Every control is a button or slider with a
/// Narrator name, so it works with the keyboard. Readers start on Loaded and stop on Unloaded.
/// </summary>
public sealed class ControlsView : Grid, IPaletteAware
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly ControlsServices _s;
    private IslandPalette? _p;
    private readonly StackPanel _main = new();
    private readonly StackPanel _page = new() { Visibility = Visibility.Collapsed };
    private readonly UniformGrid _tiles = new() { Columns = 5, Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _sliders = new();
    private readonly TextBlock _status = new() { FontSize = 11, Margin = new Thickness(2, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Dictionary<string, Button> _tileButtons = [];
    private IReadOnlyList<RadioInfo> _radios = [];
    private IReadOnlyList<BrightnessTarget> _screens = [];
    private Slider? _volume;
    private TextBlock? _volumeText;
    private Button? _muteButton;
    private readonly Dictionary<string, int> _pendingBrightness = [];
    private bool _brightnessBusy;
    private bool? _micShown;

    public ControlsView(ControlsServices services)
    {
        _s = services;
        Margin = new Thickness(4, 8, 4, 0);
        _status.FontFamily = TextFont;
        Children.Add(_main);
        Children.Add(_page);
        Loaded += (_, _) =>
        {
            _s.Audio.Changed += OnAudio;
            _s.Connectivity.Changed += OnStatus;
            _s.Power.Changed += OnPower;
            _s.Devices.Changed += OnDevices;
            _ = LoadAsync();
        };
        Unloaded += (_, _) =>
        {
            _s.Audio.Changed -= OnAudio;
            _s.Connectivity.Changed -= OnStatus;
            _s.Power.Changed -= OnPower;
            _s.Devices.Changed -= OnDevices;
        };
    }

    public void ApplyPalette(IslandPalette palette)
    {
        _p = palette;
        _status.Foreground = palette.TextSecondary;
        BuildMain();
    }

    private async Task LoadAsync()
    {
        _radios = await ConnectivityControls.RadiosAsync().ConfigureAwait(true);
        _screens = await BrightnessControls.TargetsAsync().ConfigureAwait(true);
        BuildMain();
    }

    private void BuildMain()
    {
        if (_p is not { } p)
        {
            return;
        }

        _main.Children.Clear();
        _tiles.Children.Clear();
        _tileButtons.Clear();
        _sliders.Children.Clear();

        foreach (var radio in _radios)
        {
            var r = radio;
            AddTile(r.Kind == RadioKind.WiFi ? "wifi" : "bt", r.Kind == RadioKind.WiFi ? "" : "", r.Kind == RadioKind.WiFi ? "Wi-Fi" : "Bluetooth", r.On,
                r.Present ? (r.CanToggle ? null : r.Reason) : r.Reason, async () =>
                {
                    await _s.Connectivity.SetRadioAsync(r, !r.On).ConfigureAwait(true);
                    _radios = await ConnectivityControls.RadiosAsync().ConfigureAwait(true);
                    BuildMain();
                });
        }

        var micMuted = _s.Audio.State.MicMuted;
        _micShown = micMuted;
        AddTile("mic", micMuted == true ? "" : "", "Mic", micMuted == false, micMuted is null ? "No microphone" : null, () =>
        {
            _s.Audio.SetMicMuted(_s.Audio.State.MicMuted != true);
            return Task.CompletedTask;
        });
        AddTile("dnd", "", "Focus", _s.Connectivity.DoNotDisturb, "Islet's Do Not Disturb: the island stays quiet except for critical items.", () =>
        {
            _s.Connectivity.DoNotDisturb = !_s.Connectivity.DoNotDisturb;
            BuildMain();
            return Task.CompletedTask;
        });
        if (_s.Power.Battery is not null)
        {
            AddTile("saver", "", "Saver", PowerControls.EnergySaverOn, "Windows doesn't let apps switch battery saver; this opens its settings.", () =>
            {
                PowerControls.OpenBatterySaverSettings();
                return Task.CompletedTask;
            });
        }

        _main.Children.Add(_tiles);

        // Volume: mute button, slider, percent.
        var audio = _s.Audio.State;
        (_muteButton, _volume, _volumeText) = SliderRow(audio.Muted ? "" : "", "Speaker volume", (audio.Volume ?? 0) * 100, audio.Volume is not null, v => _s.Audio.SetVolume((float)(v / 100)));
        _muteButton.Click += (_, _) => _s.Audio.SetMuted(!_s.Audio.State.Muted);
        System.Windows.Automation.AutomationProperties.SetName(_muteButton, audio.Muted ? "Unmute speakers" : "Mute speakers");

        foreach (var screen in _screens.Take(2))
        {
            var target = screen;
            var (_, slider, _) = SliderRow("", $"{target.Name} brightness", target.Level, target.Supported, v => QueueBrightness(target.Id, (int)Math.Round(v)));
            if (!target.Supported)
            {
                slider.ToolTip = target.Reason;
            }
        }

        _main.Children.Add(_sliders);

        // Status line and the two pages.
        UpdateStatus();
        _main.Children.Add(_status);
        var pages = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        pages.Children.Add(PageButton("", "Apps", ShowMixer));
        pages.Children.Add(PageButton("", "Devices", () =>
        {
            ShowDevices();
            _ = _s.Devices.RefreshBatteriesAsync();
        }));
        _main.Children.Add(pages);
    }

    private void AddTile(string id, string glyph, string label, bool on, string? note, Func<Task> click)
    {
        var p = _p!;
        var accent = new SolidColorBrush(p.Accent);
        accent.Freeze();
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, Foreground = on ? Brushes.Black : p.TextPrimary });
        content.Children.Add(new TextBlock { Text = label, FontFamily = TextFont, FontSize = 10.5, Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Foreground = on ? Brushes.Black : p.TextSecondary });
        var button = new Button
        {
            Content = content,
            Height = 54,
            Margin = new Thickness(3, 0, 3, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = note,
            Template = Rounded(on ? accent : p.Raised),
        };
        AutomationProperties.SetName(button, $"{label} {(on ? "on" : "off")}");
        if (note is not null)
        {
            AutomationProperties.SetHelpText(button, note);
        }

        button.Click += async (_, _) => await click().ConfigureAwait(true);
        _tileButtons[id] = button;
        _tiles.Children.Add(button);
    }

    private (Button Icon, Slider Slider, TextBlock Value) SliderRow(string glyph, string name, double value, bool enabled, Action<double> changed)
    {
        var p = _p!;
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        var icon = new Button { Content = glyph, FontFamily = IconFont, FontSize = 14, Width = 28, Height = 26, Foreground = p.TextPrimary, Template = Rounded(Brushes.Transparent), Cursor = System.Windows.Input.Cursors.Hand };
        row.Children.Add(icon);
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = value, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, SmallChange = 2, LargeChange = 10 };
        IslandStyles.AccentSlider(slider, p.Accent);
        AutomationProperties.SetName(slider, name);
        Grid.SetColumn(slider, 1);
        row.Children.Add(slider);
        var text = new TextBlock { Text = enabled ? $"{value:0}%" : "—", FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        Grid.SetColumn(text, 2);
        row.Children.Add(text);
        slider.ValueChanged += (_, e) =>
        {
            // Only the owner's own drags and keys change the system; refreshes don't echo back.
            if (slider.IsMouseCaptureWithin || slider.IsKeyboardFocusWithin)
            {
                text.Text = $"{e.NewValue:0}%";
                changed(e.NewValue);
            }
        };
        _sliders.Children.Add(row);
        return (icon, slider, text);
    }

    private void OnAudio(object? sender, EndpointState state)
    {
        if (_volume is null || _p is null)
        {
            return;
        }

        if (!_volume.IsMouseCaptureWithin && state.Volume is { } v)
        {
            _volume.Value = v * 100;
            _volumeText!.Text = state.Muted ? "Muted" : $"{v * 100:0}%";
        }

        _muteButton!.Content = state.Muted ? "" : "";
        AutomationProperties.SetName(_muteButton, state.Muted ? "Unmute speakers" : "Mute speakers");
        // Only a mic change rebuilds the tiles; volume changes must not interrupt a slider drag.
        if (state.MicMuted != _micShown && !_volume.IsMouseCaptureWithin)
        {
            BuildMain();
        }
    }

    private void OnStatus(object? sender, NetworkState state) => UpdateStatus();

    private void OnPower(object? sender, Islet.Core.Pet.BatteryReading? reading) => UpdateStatus();

    private void OnDevices(object? sender, EventArgs e)
    {
        if (_page.Visibility == Visibility.Visible && _page.Tag as string == "devices")
        {
            ShowDevices();
        }
    }

    private void UpdateStatus()
    {
        var battery = _s.Power.Battery is { } b ? $"{b.Percent}%{(b.Charging ? " · charging" : string.Empty)}" : null;
        _status.Text = string.Join("   ", new[] { battery is null ? null : $"Battery {battery}", Connectivity.Describe(_s.Connectivity.Network) }.Where(t => t is not null));
    }

    // DDC/CI is slow: only the latest value per screen is sent, one call at a time.
    private void QueueBrightness(string id, int percent)
    {
        _pendingBrightness[id] = percent;
        if (!_brightnessBusy)
        {
            _ = SendBrightnessAsync();
        }
    }

    private async Task SendBrightnessAsync()
    {
        _brightnessBusy = true;
        while (_pendingBrightness.Count > 0)
        {
            var (id, percent) = _pendingBrightness.First();
            _pendingBrightness.Remove(id);
            await BrightnessControls.SetAsync(id, percent).ConfigureAwait(true);
        }

        _brightnessBusy = false;
    }

    private void ShowMixer()
    {
        var mixer = new MixerView(_p!);
        ShowPage("apps", "Apps", new ScrollViewer { Content = mixer, MaxHeight = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        mixer.Refresh();
    }

    private void ShowDevices()
    {
        var p = _p!;
        var list = new StackPanel();
        var devices = _s.Devices.Devices;
        if (devices.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = "No Bluetooth or USB devices.", FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, Margin = new Thickness(4, 6, 0, 0) });
        }

        foreach (var d in devices)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = d.Kind == DeviceKind.Bluetooth ? "" : "", FontFamily = IconFont, FontSize = 14, Foreground = d.Connected ? p.TextPrimary : p.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
            var name = new TextBlock { Text = d.Name, FontFamily = TextFont, FontSize = 12, Foreground = p.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var state = d.Kind == DeviceKind.UsbStorage ? "Plugged in" : d.Connected ? "Connected" : "Paired";
            var detail = new TextBlock { Text = d.Battery is { } level ? $"{state} · {level}%" : state, FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(detail, 2);
            row.Children.Add(detail);
            AutomationProperties.SetName(row, $"{d.Name}, {detail.Text}");
            list.Children.Add(row);
        }

        ShowPage("devices", "Devices", new ScrollViewer { Content = list, MaxHeight = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    private void ShowPage(string id, string title, UIElement content)
    {
        var p = _p!;
        _page.Children.Clear();
        _page.Tag = id;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        var back = PageButton("", "Back", ShowMain);
        header.Children.Add(back);
        header.Children.Add(new TextBlock { Text = title, FontFamily = TextFont, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        _page.Children.Add(header);
        _page.Children.Add(content);
        _main.Visibility = Visibility.Collapsed;
        _page.Visibility = Visibility.Visible;
        back.Focus();
    }

    private void ShowMain()
    {
        _page.Visibility = Visibility.Collapsed;
        _page.Tag = null;
        _main.Visibility = Visibility.Visible;
    }

    private Button PageButton(string glyph, string label, Action click)
    {
        var p = _p!;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12, Foreground = p.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12, Foreground = p.TextPrimary, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, Height = 28, Padding = new Thickness(10, 0, 12, 0), Margin = new Thickness(0, 0, 6, 0), Template = Rounded(p.Raised), Cursor = System.Windows.Input.Cursors.Hand };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => click();
        return button;
    }

    private static ControlTemplate Rounded(Brush fill)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        border.SetValue(Border.BackgroundProperty, fill);
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
}
