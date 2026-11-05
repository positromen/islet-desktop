using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.App.Hosting;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class GeneralPage : Page, IDisposable
{
    private readonly GeneralViewModel _viewModel;

    public GeneralPage(ISettingsService settings, AppInfo info)
    {
        _viewModel = new GeneralViewModel(settings, info);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

public sealed record DelayOption(int Seconds, string Label);

public sealed record SaverOption(Islet.Core.Power.PowerSaverMode Mode, string Label);

/// <summary>
/// [ObservableProperty] generates the property, its change notification and an On…Changed hook
/// (like Kotlin's observable delegates).
/// </summary>
public sealed partial class GeneralViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private bool _applying;

    public GeneralViewModel(ISettingsService settings, AppInfo info)
    {
        _settings = settings;
        SafeMode = info.SafeMode;
        SafeModeMessage = $"{info.SafeModeReason}. Islet uses software rendering, with no effects or animations, until it runs for a minute without crashing.";
        LoadWarning = settings.LoadWarning ?? string.Empty;
        Apply(settings.Current);
        settings.Changed += OnSettingsChanged;
    }

    public IReadOnlyList<DelayOption> DelayOptions { get; } =
    [
        new(0, "No delay"),
        new(10, "10 seconds"),
        new(30, "30 seconds"),
        new(60, "1 minute"),
        new(120, "2 minutes"),
    ];

    public IReadOnlyList<SaverOption> SaverOptions { get; } =
    [
        new(Islet.Core.Power.PowerSaverMode.Auto, "Below 20% or Energy Saver"),
        new(Islet.Core.Power.PowerSaverMode.Always, "Always"),
        new(Islet.Core.Power.PowerSaverMode.Off, "Never"),
    ];

    public bool SafeMode { get; }

    public string SafeModeMessage { get; }

    public string LoadWarning { get; }

    public bool HasLoadWarning => LoadWarning.Length > 0;

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial int StartDelaySeconds { get; set; }

    [ObservableProperty]
    public partial Islet.Core.Power.PowerSaverMode PowerSaver { get; set; }

    partial void OnPowerSaverChanged(Islet.Core.Power.PowerSaverMode value) =>
        Save(s => s with { General = s.General with { PowerSaver = value } });

    public void Dispose() => _settings.Changed -= OnSettingsChanged;

    partial void OnStartWithWindowsChanged(bool value) =>
        Save(s => s with { General = s.General with { StartWithWindows = value } });

    partial void OnStartDelaySecondsChanged(int value) =>
        Save(s => s with { General = s.General with { StartDelaySeconds = value } });

    private void Save(Func<IsletSettings, IsletSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(change);
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e) => Apply(e.Current);

    private void Apply(IsletSettings settings)
    {
        _applying = true;
        StartWithWindows = settings.General.StartWithWindows;
        StartDelaySeconds = settings.General.StartDelaySeconds;
        PowerSaver = settings.General.PowerSaver;
        _applying = false;
    }
}
