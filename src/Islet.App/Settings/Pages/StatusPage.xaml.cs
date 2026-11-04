using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Islet.App.SystemStatus;
using Islet.Core.Settings;
using Islet.Core.SystemStatus;

namespace Islet.App.Settings.Pages;

public sealed partial class StatusPage : Page, IDisposable
{
    private readonly StatusViewModel _viewModel;

    public StatusPage(ISettingsService settings, SensorHelper sensors)
    {
        _viewModel = new StatusViewModel(settings, sensors);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

/// <summary>Every change saves at once and applies live.</summary>
public sealed partial class StatusViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly SensorHelper _sensors;
    private bool _applying;

    public StatusViewModel(ISettingsService settings, SensorHelper sensors)
    {
        _settings = settings;
        _sensors = sensors;
        Apply(settings.Current);
        ShowSensors();
        settings.Changed += OnChanged;
        sensors.Changed += OnSensorsChanged;
    }

    [ObservableProperty]
    public partial string SensorTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SensorDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanStartSensors { get; set; }

    [ObservableProperty]
    public partial string? First { get; set; }

    [ObservableProperty]
    public partial string? Second { get; set; }

    [ObservableProperty]
    public partial double Refresh { get; set; }

    [ObservableProperty]
    public partial bool Alerts { get; set; }

    public string RefreshLabel => string.Create(CultureInfo.CurrentCulture, $"{Refresh:0.#} s while the Status mode is open; readings beside the pill every {SampleDemand.Compact(Refresh).TotalSeconds:0} s");

    public void Dispose()
    {
        _settings.Changed -= OnChanged;
        _sensors.Changed -= OnSensorsChanged;
    }

    [RelayCommand]
    private void StartSensors() => _sensors.Start();

    [RelayCommand]
    private static void CopyPawnIo() => Clipboard.SetText(SensorHelperText.PawnIoCommand);

    private void OnSensorsChanged(object? sender, EventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(ShowSensors);

    private void ShowSensors()
    {
        (SensorTitle, SensorDetail) = SensorHelperText.Describe(_sensors.Phase, _sensors.Report);
        CanStartSensors = _sensors.CanStart;
    }

    partial void OnFirstChanged(string? value) => Save(s => s with { CompactFirst = string.IsNullOrEmpty(value) ? null : value });

    partial void OnSecondChanged(string? value) => Save(s => s with { CompactSecond = string.IsNullOrEmpty(value) ? null : value });

    partial void OnRefreshChanged(double value)
    {
        OnPropertyChanged(nameof(RefreshLabel));
        Save(s => s with { RefreshSeconds = value });
    }

    partial void OnAlertsChanged(bool value) => Save(s => s with { Alerts = value });

    private void Save(Func<StatusSettings, StatusSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { Status = change(s.Status).Normalized() });
        }
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current));

    private void Apply(IsletSettings s)
    {
        _applying = true;
        var status = s.Status.Normalized();
        First = status.CompactFirst ?? string.Empty;
        Second = status.CompactSecond ?? string.Empty;
        Refresh = status.RefreshSeconds;
        Alerts = status.Alerts;
        _applying = false;
    }
}
