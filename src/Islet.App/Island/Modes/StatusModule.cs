using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Islet.App.SystemStatus;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Settings;
using Islet.Core.SystemStatus;
using Islet.Platform.Power;
using Islet.Platform.SystemInfo;

namespace Islet.App.Island.Modes;

/// <summary>SYS-01..14: the System status mode — tiles, per-core bars, top apps, drives and battery health.</summary>
public sealed class StatusModule : IIslandModule, IIslandModuleUpdates, IDisposable
{
    private readonly SystemSampler _sampler;
    private readonly ISettingsService _settings;
    private readonly DashboardService _dashboard;

    public StatusModule(SystemSampler sampler, ISettingsService settings, DashboardService dashboard)
    {
        _sampler = sampler;
        _settings = settings;
        _dashboard = dashboard;
        _sampler.Sampled += OnSampled;
    }

    public event EventHandler? Updated;

    public string Id => "status";

    public string Title => "Status";

    public string Glyph => "";

    public int Order => 4;

    public double ExpandedHeight => 312;

    public string PeekSummary => _sampler.Latest is { } s ? $"CPU {s.CpuPercent:0}% · RAM {s.MemoryPercent:0}%" : "System status";

    public object CreateExpandedView() => new StatusView(_sampler, _settings, _dashboard);

    public void Activate()
    {
        // The view asks the sampler for readings while it's on screen.
    }

    public void Deactivate()
    {
        // Nothing runs once the view is gone.
    }

    public void Dispose() => _sampler.Sampled -= OnSampled;

    private void OnSampled(object? sender, SystemSample e) => Updated?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// The expanded Status view. While loaded it demands samples at the refresh setting and takes a
/// process snapshot every two samples (off the UI thread); unloaded, it withdraws both.
/// </summary>
public sealed class StatusView : StackPanel, IPaletteAware
{
    private const string Owner = "status-mode";
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    private readonly SystemSampler _sampler;
    private readonly ISettingsService _settings;
    private readonly DashboardService _dashboard;
    private readonly Grid _tiles = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly Canvas _cores = new() { Height = 26, Margin = new Thickness(2, 0, 2, 8) };
    private readonly StackPanel _top = new();
    private readonly TextBlock _footer = new() { FontSize = 11, Margin = new Thickness(2, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock[] _values = new TextBlock[4];
    private readonly TextBlock[] _details = new TextBlock[4];
    private IslandPalette? _p;
    private ProcessMetric _metric = ProcessMetric.Cpu;
    private IReadOnlyList<ProcessReading>? _lastSnapshot;
    private DateTimeOffset _lastSnapshotAt;
    private bool _snapshotBusy;
    private int _samples;
    private Button? _cpuButton;
    private Button? _memoryButton;
    private BatteryHealth? _battery;

    public StatusView(SystemSampler sampler, ISettingsService settings, DashboardService dashboard)
    {
        _sampler = sampler;
        _settings = settings;
        _dashboard = dashboard;
        Margin = new Thickness(4, 8, 4, 0);
        _footer.FontFamily = TextFont;
        AutomationProperties.SetName(this, "System status");
        // The island keeps the current mode's view loaded while collapsed (hidden); sample only while it's visible.
        IsVisibleChanged += (_, _) => Demand(IsVisible);
        Loaded += (_, _) =>
        {
            _sampler.Sampled += OnSampled;
            Demand(IsVisible);
            _ = LoadBatteryAsync();
        };
        Unloaded += (_, _) =>
        {
            _sampler.Sampled -= OnSampled;
            Demand(false);
        };
    }

    private void Demand(bool on)
    {
        _sampler.WantTemperatures(Owner, on);
        _sampler.Demand(Owner, on ? SampleDemand.Expanded(_settings.Current.Status.Normalized().RefreshSeconds) : null);
    }

    public void ApplyPalette(IslandPalette palette)
    {
        _p = palette;
        Build();
        if (_sampler.Latest is { } s)
        {
            Show(s);
        }
    }

    private void Build()
    {
        var p = _p!;
        Children.Clear();
        _tiles.Children.Clear();
        _tiles.ColumnDefinitions.Clear();
        string[] labels = ["CPU", "GPU", "Memory", "Network"];
        for (var i = 0; i < 4; i++)
        {
            _tiles.ColumnDefinitions.Add(new ColumnDefinition());
            var tile = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0) };
            tile.Children.Add(new TextBlock { Text = labels[i], FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary });
            _values[i] = new TextBlock { FontFamily = DisplayFont, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, Text = "–" };
            System.Windows.Documents.Typography.SetNumeralAlignment(_values[i], FontNumeralAlignment.Tabular);
            tile.Children.Add(_values[i]);
            _details[i] = new TextBlock { FontFamily = TextFont, FontSize = 10.5, Foreground = p.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis };
            tile.Children.Add(_details[i]);
            var border = new Border { Background = p.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 6, 8, 6), Child = tile };
            AutomationProperties.SetName(border, labels[i]);
            Grid.SetColumn(border, i);
            _tiles.Children.Add(border);
        }

        Children.Add(_tiles);
        Children.Add(_cores);

        var header = new Grid { Margin = new Thickness(2, 0, 0, 4) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = "Top apps", FontFamily = TextFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        var switcher = new StackPanel { Orientation = Orientation.Horizontal };
        _cpuButton = Chip("CPU", () => SetMetric(ProcessMetric.Cpu));
        _memoryButton = Chip("Memory", () => SetMetric(ProcessMetric.Memory));
        switcher.Children.Add(_cpuButton);
        switcher.Children.Add(_memoryButton);
        Grid.SetColumn(switcher, 1);
        header.Children.Add(switcher);
        Children.Add(header);
        Children.Add(_top);
        var footer = new Grid();
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(_footer);
        var dashboard = Chip("Dashboard", _dashboard.Open);
        AutomationProperties.SetName(dashboard, "Open the system dashboard");
        dashboard.Template = RoundedTemplate(p.Raised);
        dashboard.Foreground = p.TextPrimary;
        dashboard.Margin = new Thickness(8, 4, 0, 0);
        _footer.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(dashboard, 1);
        footer.Children.Add(dashboard);
        Children.Add(footer);
        PaintChips();
    }

    private void OnSampled(object? sender, SystemSample sample)
    {
        Show(sample);
        if (++_samples % 2 == 1 && !_snapshotBusy)
        {
            _ = SnapshotAsync();
        }
    }

    private void Show(SystemSample s)
    {
        if (_p is null)
        {
            return;
        }

        _values[0].Text = $"{s.CpuPercent:0}%";
        // Temperatures lead the tile's small line: it fits about a dozen characters.
        _details[0].Text = s.CpuCelsius is { } cpuHeat ? $"{cpuHeat:0}°C · {s.CorePercents.Count} cores" : $"{s.CorePercents.Count} cores";
        _values[1].Text = s.GpuPercent is { } g ? $"{g:0}%" : "n/a";
        _details[1].Text = s.GpuCelsius is { } c ? $"{c:0}°C" : s.GpuAsleep ? "asleep" : string.Empty;
        _values[2].Text = $"{s.MemoryPercent:0}%";
        _details[2].Text = $"{Metrics.Size(s.MemoryUsedBytes).Replace(" GB", string.Empty, StringComparison.Ordinal)}/{Metrics.Size(s.MemoryTotalBytes)}";
        _values[3].Text = Metrics.Rate(s.DownloadBytesPerSecond).Replace(" ", " ", StringComparison.Ordinal);
        _values[3].FontSize = 15;
        _details[3].Text = $"↑ {Metrics.Rate(s.UploadBytesPerSecond)}";
        AutomationProperties.SetHelpText(_tiles, $"CPU {s.CpuPercent:0}%, memory {s.MemoryPercent:0}%");
        DrawCores(s.CorePercents);
        var disk = s.DiskBusyPercent is { } d ? $"Disk {d:0}%   " : string.Empty;
        var drives = disk + string.Join("  ", s.Drives.Select(x => $"{x.Name} {x.UsedPercent:0}%"));
        var battery = _battery is { HealthPercent: { } h } b ? $"   Battery health {h:0}%{(b.PowerText is { } power ? $" · {power}" : string.Empty)}" : string.Empty;
        AutomationProperties.SetName(_footer, string.Join(", ", s.Drives.Select(x => $"{x.Name} {x.UsedPercent:0}% of {Metrics.Size(x.TotalBytes)} used")));
        _footer.Text = drives + battery;
        _footer.Foreground = _p.TextSecondary;
    }

    private void DrawCores(IReadOnlyList<double> cores)
    {
        _cores.Children.Clear();
        if (cores.Count == 0 || _p is null)
        {
            return;
        }

        var width = Math.Max(1, (ActualWidth - 8 - ((cores.Count - 1) * 3)) / cores.Count);
        var accent = new SolidColorBrush(_p.Accent);
        accent.Freeze();
        for (var i = 0; i < cores.Count; i++)
        {
            var x = i * (width + 3);
            _cores.Children.Add(new Rectangle { Width = width, Height = 26, RadiusX = 2, RadiusY = 2, Fill = _p.Raised });
            Canvas.SetLeft(_cores.Children[^1], x);
            var h = Math.Max(2, 26 * cores[i] / 100);
            var bar = new Rectangle { Width = width, Height = h, RadiusX = 2, RadiusY = 2, Fill = accent };
            Canvas.SetLeft(bar, x);
            Canvas.SetTop(bar, 26 - h);
            _cores.Children.Add(bar);
        }

        AutomationProperties.SetName(_cores, $"Cores: {string.Join(", ", cores.Select(c => $"{c:0}%"))}");
    }

    private async Task SnapshotAsync()
    {
        _snapshotBusy = true;
        try
        {
            var now = await Task.Run(ProcessSnapshots.Take).ConfigureAwait(true);
            var at = DateTimeOffset.UtcNow;
            if (_lastSnapshot is { } before)
            {
                var top = ProcessRanking.Top(before, now, at - _lastSnapshotAt, Environment.ProcessorCount, _metric);
                ShowTop(top);
            }

            _lastSnapshot = now;
            _lastSnapshotAt = at;
        }
        finally
        {
            _snapshotBusy = false;
        }
    }

    private void ShowTop(IReadOnlyList<ProcessUsage> top)
    {
        var p = _p!;
        _top.Children.Clear();
        foreach (var app in top)
        {
            var row = new Grid { Margin = new Thickness(2, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            var name = app.Processes > 1 ? $"{app.Name} ({app.Processes})" : app.Name;
            row.Children.Add(new TextBlock { Text = name, FontFamily = TextFont, FontSize = 12, Foreground = p.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
            var cpu = new TextBlock { Text = $"{app.CpuPercent:0.0}%", FontFamily = TextFont, FontSize = 12, Foreground = _metric == ProcessMetric.Cpu ? p.TextPrimary : p.TextSecondary, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(cpu, 1);
            row.Children.Add(cpu);
            var memory = new TextBlock { Text = Metrics.Size(app.PrivateBytes), FontFamily = TextFont, FontSize = 12, Foreground = _metric == ProcessMetric.Memory ? p.TextPrimary : p.TextSecondary, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(memory, 2);
            row.Children.Add(memory);
            AutomationProperties.SetName(row, $"{name}: CPU {app.CpuPercent:0.0}%, memory {Metrics.Size(app.PrivateBytes)}");
            _top.Children.Add(row);
        }
    }

    private void SetMetric(ProcessMetric metric)
    {
        _metric = metric;
        PaintChips();
        _lastSnapshot = null;
        _ = SnapshotAsync();
    }

    private static Button Chip(string label, Action click)
    {
        var button = new Button { Content = label, FontFamily = TextFont, FontSize = 11, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(4, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand };
        AutomationProperties.SetName(button, $"Sort by {label}");
        button.Click += (_, _) => click();
        return button;
    }

    private void PaintChips()
    {
        if (_p is null || _cpuButton is null || _memoryButton is null)
        {
            return;
        }

        var accent = new SolidColorBrush(_p.Accent);
        accent.Freeze();
        foreach (var (button, on) in new[] { (_cpuButton, _metric == ProcessMetric.Cpu), (_memoryButton, _metric == ProcessMetric.Memory) })
        {
            button.Template = RoundedTemplate(on ? accent : _p.Raised);
            button.Foreground = on ? Brushes.Black : _p.TextPrimary;
        }
    }

    private async Task LoadBatteryAsync()
    {
        _battery = await Task.Run(BatteryHealthReader.Read).ConfigureAwait(true);
    }

    private static ControlTemplate RoundedTemplate(Brush fill)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetValue(Border.BackgroundProperty, fill);
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
}
