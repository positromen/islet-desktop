using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.Core.Controls;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class ControlsPage : Page, IDisposable
{
    private readonly ControlsViewModel _viewModel;

    public ControlsPage(ISettingsService settings)
    {
        _viewModel = new ControlsViewModel(settings);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

/// <summary>Every change saves at once and applies live.</summary>
public sealed partial class ControlsViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private bool _applying;

    public ControlsViewModel(ISettingsService settings)
    {
        _settings = settings;
        Apply(settings.Current);
        settings.Changed += OnChanged;
    }

    [ObservableProperty]
    public partial bool ReplaceFlyout { get; set; }

    [ObservableProperty]
    public partial double Step { get; set; }

    [ObservableProperty]
    public partial bool HeadphoneAlerts { get; set; }

    [ObservableProperty]
    public partial bool UsbAlerts { get; set; }

    public string StepLabel => string.Create(CultureInfo.CurrentCulture, $"{Step:0}% per key press or wheel notch");

    public void Dispose() => _settings.Changed -= OnChanged;

    partial void OnReplaceFlyoutChanged(bool value) => Save(c => c with { ReplaceVolumeFlyout = value });

    partial void OnStepChanged(double value)
    {
        OnPropertyChanged(nameof(StepLabel));
        Save(c => c with { WheelStepPercent = (int)value });
    }

    partial void OnHeadphoneAlertsChanged(bool value) => Save(c => c with { HeadphoneAlerts = value });

    partial void OnUsbAlertsChanged(bool value) => Save(c => c with { UsbAlerts = value });

    private void Save(Func<ControlsSettings, ControlsSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { Controls = change(s.Controls).Normalized() });
        }
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current));

    private void Apply(IsletSettings s)
    {
        _applying = true;
        var c = s.Controls.Normalized();
        ReplaceFlyout = c.ReplaceVolumeFlyout;
        Step = c.WheelStepPercent;
        HeadphoneAlerts = c.HeadphoneAlerts;
        UsbAlerts = c.UsbAlerts;
        _applying = false;
    }
}
