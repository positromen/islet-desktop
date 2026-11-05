using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class NetworkPage : Page, IDisposable
{
    private readonly NetworkViewModel _viewModel;

    public NetworkPage(ISettingsService settings)
    {
        _viewModel = new NetworkViewModel(settings);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

/// <summary>PLT-01: every feature that goes online, each with its own switch.</summary>
public sealed partial class NetworkViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private bool _applying;

    public NetworkViewModel(ISettingsService settings)
    {
        _settings = settings;
        Apply(settings.Current);
        settings.Changed += OnChanged;
    }

    [ObservableProperty]
    public partial bool LyricsEnabled { get; set; }

    [ObservableProperty]
    public partial bool CheckForUpdates { get; set; }

    partial void OnCheckForUpdatesChanged(bool value)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { General = s.General with { CheckForUpdates = value } });
        }
    }

    public void Dispose() => _settings.Changed -= OnChanged;

    partial void OnLyricsEnabledChanged(bool value)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { Music = s.Music with { LyricsEnabled = value } });
        }
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e) =>
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current));

    private void Apply(IsletSettings s)
    {
        _applying = true;
        LyricsEnabled = s.Music.LyricsEnabled;
        CheckForUpdates = s.General.CheckForUpdates;
        _applying = false;
    }
}
