using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Islet.App.ClipHistory;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class ClipboardPage : Page, IDisposable
{
    private readonly ClipboardViewModel _viewModel;

    public ClipboardPage(ISettingsService settings, ClipboardService clipboard)
    {
        _viewModel = new ClipboardViewModel(settings, clipboard);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

public sealed partial class ClipboardViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly ClipboardService _clipboard;
    private bool _applying;

    public ClipboardViewModel(ISettingsService settings, ClipboardService clipboard)
    {
        _settings = settings;
        _clipboard = clipboard;
        Apply(settings.Current);
        settings.Changed += OnSettingsChanged;
        clipboard.Changed += OnClipboardChanged;
    }

    public IReadOnlyList<int> ItemOptions { get; } = [50, 100, 200, 500, 1000, 2000];

    public IReadOnlyList<int> DayOptions { get; } = [1, 7, 30, 90, 365];

    [ObservableProperty]
    public partial bool Enabled { get; set; }

    [ObservableProperty]
    public partial bool Paused { get; set; }

    [ObservableProperty]
    public partial bool ShowCopied { get; set; }

    [ObservableProperty]
    public partial bool LinkPreviews { get; set; }

    [ObservableProperty]
    public partial int MaxItems { get; set; }

    [ObservableProperty]
    public partial int MaxDays { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _clipboard.Changed -= OnClipboardChanged;
    }

    // Opens only while history is on (the window would just say it's off).
    [RelayCommand]
    private void Open()
    {
        if (_clipboard.Enabled)
        {
            ((App)System.Windows.Application.Current).ToggleClipboard();
        }
    }

    [RelayCommand]
    private void Clear() => _clipboard.Clear();

    partial void OnEnabledChanged(bool value) => Save(s => s with { Clipboard = s.Clipboard with { Enabled = value } });

    partial void OnPausedChanged(bool value) => Save(s => s with { Clipboard = s.Clipboard with { Paused = value } });

    partial void OnShowCopiedChanged(bool value) => Save(s => s with { Clipboard = s.Clipboard with { ShowCopied = value } });

    partial void OnLinkPreviewsChanged(bool value) => Save(s => s with { Clipboard = s.Clipboard with { LinkPreviews = value } });

    partial void OnMaxItemsChanged(int value) => Save(s => s with { Clipboard = s.Clipboard with { MaxItems = value } });

    partial void OnMaxDaysChanged(int value) => Save(s => s with { Clipboard = s.Clipboard with { MaxDays = value } });

    private void Save(Func<IsletSettings, IsletSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(change);
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e) =>
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Apply(e.Current));

    private void OnClipboardChanged(object? sender, EventArgs e) => UpdateStatus();

    private void Apply(IsletSettings settings)
    {
        _applying = true;
        var clipboard = settings.Clipboard.Normalized();
        Enabled = clipboard.Enabled;
        Paused = clipboard.Paused;
        ShowCopied = clipboard.ShowCopied;
        LinkPreviews = clipboard.LinkPreviews;
        MaxItems = ItemOptions.MinBy(o => Math.Abs(o - clipboard.MaxItems));
        MaxDays = DayOptions.MinBy(o => Math.Abs(o - clipboard.MaxDays));
        _applying = false;
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var count = _clipboard.Items.Count;
        var pinned = _clipboard.Items.Count(i => i.Pinned);
        Status = !_clipboard.Enabled ? "History is off." : $"{count} item{(count == 1 ? string.Empty : "s")} saved{(pinned > 0 ? $", {pinned} pinned" : string.Empty)}.";
    }
}
