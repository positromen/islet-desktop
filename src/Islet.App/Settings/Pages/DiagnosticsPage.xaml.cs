using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Islet.App.Hosting;
using Islet.Core;
using Islet.Core.Capabilities;
using Islet.Core.Diagnostics;
using Islet.Platform.Windows;
using Serilog;

namespace Islet.App.Settings.Pages;

public sealed partial class DiagnosticsPage : Page, IDisposable
{
    private readonly DiagnosticsViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    public DiagnosticsPage(ICapabilityRegistry capabilities, IRecentLog recentLog, Redactor redactor, IsletPaths paths, AppInfo info)
    {
        _viewModel = new DiagnosticsViewModel(capabilities, recentLog, redactor, paths, info, Dispatcher);
        DataContext = _viewModel;
        InitializeComponent();

        // Counters refresh once a second, only while the page is on screen.
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => _viewModel.Refresh(), Dispatcher);
        _timer.Stop();
        Loaded += (_, _) =>
        {
            _viewModel.Refresh();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    public void Dispose()
    {
        _timer.Stop();
        _viewModel.Dispose();
    }
}

public sealed record InfoRow(string Label, string Value);

public sealed record CapabilityRow(string Name, string StateText, Brush StateBrush, string Reason, string? FixLabel, string? FixTarget)
{
    public bool HasFix => FixTarget is not null;

    private static readonly Brush Success = Frozen("#34C77B");
    private static readonly Brush Attention = Frozen("#FFB020");
    private static readonly Brush Danger = Frozen("#FF4D4F");
    private static readonly Brush Pending = Frozen("#8D95A3");

    public static CapabilityRow From(Capability c) => new(
        c.Name,
        c.State switch
        {
            CapabilityState.Available => "Available",
            CapabilityState.Partial => "Limited",
            CapabilityState.Unavailable => "Unavailable",
            _ => "Checking",
        },
        c.State switch
        {
            CapabilityState.Available => Success,
            CapabilityState.Partial => Attention,
            CapabilityState.Unavailable => Danger,
            _ => Pending,
        },
        c.Reason ?? string.Empty,
        c.Fix?.Label,
        c.Fix?.Target);

    private static SolidColorBrush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

public sealed partial class DiagnosticsViewModel : ObservableObject, IDisposable
{
    private const string CopyText = "Copy redacted report";

    private readonly ICapabilityRegistry _capabilities;
    private readonly IRecentLog _recentLog;
    private readonly Redactor _redactor;
    private readonly AppInfo _info;
    private readonly Dispatcher _dispatcher;
    private readonly Process _process = Process.GetCurrentProcess();
    private TimeSpan _lastCpu;
    private DateTimeOffset _lastSample;

    public DiagnosticsViewModel(ICapabilityRegistry capabilities, IRecentLog recentLog, Redactor redactor, IsletPaths paths, AppInfo info, Dispatcher dispatcher)
    {
        _capabilities = capabilities;
        _recentLog = recentLog;
        _redactor = redactor;
        _info = info;
        _dispatcher = dispatcher;
        _lastCpu = _process.TotalProcessorTime;
        _lastSample = DateTimeOffset.UtcNow;

        About =
        [
            new("Version", $"{Branding.AppName} {AppInfo.Version}{(AppInfo.IsDebugBuild ? " (debug build)" : string.Empty)}"),
            new(".NET", AppInfo.RuntimeVersion),
            new("Windows", OsInfo.Current().ToString()),
            new("Safe mode", info.SafeMode ? $"On: {info.SafeModeReason}" : "Off"),
            new("Data folder", paths.Root),
        ];

        ReloadCapabilities();
        capabilities.Changed += OnCapabilityChanged;
    }

    public IReadOnlyList<InfoRow> About { get; }

    public ObservableCollection<CapabilityRow> Capabilities { get; } = [];

    public ObservableCollection<InfoRow> Problems { get; } = [];

    public ObservableCollection<InfoRow> Performance { get; } = [];

    [ObservableProperty]
    public partial bool HasNoProblems { get; set; } = true;

    [ObservableProperty]
    public partial string CopyButtonText { get; set; } = CopyText;

    public void Dispose()
    {
        _capabilities.Changed -= OnCapabilityChanged;
        _process.Dispose();
    }

    public void Refresh()
    {
        _process.Refresh();
        var now = DateTimeOffset.UtcNow;
        var cpu = _process.TotalProcessorTime;
        var elapsed = (now - _lastSample).TotalMilliseconds;
        var percent = elapsed > 0 ? (cpu - _lastCpu).TotalMilliseconds / elapsed / Environment.ProcessorCount * 100 : 0;
        _lastCpu = cpu;
        _lastSample = now;

        var c = CultureInfo.InvariantCulture;
        InfoRow[] rows =
        [
            new("CPU", string.Create(c, $"{percent:0.0}% (all cores)")),
            new("Private memory", string.Create(c, $"{_process.PrivateMemorySize64 / (1024.0 * 1024):0.0} MB")),
            new("Working set", string.Create(c, $"{_process.WorkingSet64 / (1024.0 * 1024):0.0} MB")),
            new("Managed heap", string.Create(c, $"{GC.GetTotalMemory(false) / (1024.0 * 1024):0.0} MB")),
            new("GC 0 / 1 / 2", string.Create(c, $"{GC.CollectionCount(0)} / {GC.CollectionCount(1)} / {GC.CollectionCount(2)}")),
            new("Threads", _process.Threads.Count.ToString(c)),
            new("Handles", _process.HandleCount.ToString(c)),
            new("Uptime", _info.Uptime.ToString(@"hh\:mm\:ss", c)),
        ];
        Replace(Performance, rows);

        var problems = _recentLog.Problems.Reverse()
            .Select(p => new InfoRow($"{p.Time.ToLocalTime():HH:mm:ss} {p.Level}", p.Message))
            .ToList();
        if (problems.Count != Problems.Count || !problems.SequenceEqual(Problems))
        {
            Replace(Problems, problems);
        }

        HasNoProblems = Problems.Count == 0;
    }

    [RelayCommand]
    private async Task CopyReportAsync()
    {
        Clipboard.SetText(_redactor.Redact(BuildReport()));
        Log.Information("Redacted diagnostics report copied");
        CopyButtonText = "Copied";
        await Task.Delay(TimeSpan.FromSeconds(2));
        CopyButtonText = CopyText;
    }

    [RelayCommand]
    private static void OpenFix(string? target)
    {
        // Only Settings pages and web links; never an arbitrary program.
        if (target is null || !(target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)
            || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }

    private string BuildReport()
    {
        Refresh();
        var text = new StringBuilder();
        var c = CultureInfo.InvariantCulture;
        text.AppendLine(c, $"{Branding.AppName} diagnostics report ({DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz})");
        Section(text, "About", About.Select(r => $"{r.Label}: {r.Value}"));
        Section(text, "Capabilities", _capabilities.All.Select(x => $"{x.Name}: {x.State}. {x.Reason}"));
        Section(text, "Recent errors", Problems.Count == 0 ? ["None"] : Problems.Select(r => $"{r.Label} {r.Value}"));
        Section(text, "Performance", Performance.Select(r => $"{r.Label}: {r.Value}"));
        var lines = _recentLog.Lines;
        Section(text, $"Last {lines.Count} log lines", lines);
        return text.ToString();
    }

    private static void Section(StringBuilder text, string title, IEnumerable<string> lines)
    {
        text.AppendLine().AppendLine(title);
        foreach (var line in lines)
        {
            text.AppendLine(line);
        }
    }

    private void OnCapabilityChanged(object? sender, CapabilityChangedEventArgs e) =>
        _dispatcher.BeginInvoke(ReloadCapabilities);

    private void ReloadCapabilities() => Replace(Capabilities, _capabilities.All.Select(CapabilityRow.From));

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
