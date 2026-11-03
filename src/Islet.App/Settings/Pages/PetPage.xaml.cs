using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.App.Pet;
using Islet.Core.Pet;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class PetPage : Page, IDisposable
{
    private readonly PetViewModel _viewModel;
    private readonly PetController _pet;

    public PetPage(ISettingsService settings, PetController pet)
    {
        _pet = pet;
        _viewModel = new PetViewModel(settings);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();

    private void OnFind(object sender, RoutedEventArgs e) => _pet.FindMe();
}

/// <summary>Every change saves at once and the pet applies it live.</summary>
public sealed partial class PetViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private bool _applying;

    public PetViewModel(ISettingsService settings)
    {
        _settings = settings;
        Apply(settings.Current);
        settings.Changed += OnChanged;
    }

    [ObservableProperty]
    public partial bool Visible { get; set; }

    [ObservableProperty]
    public partial string? Character { get; set; }

    [ObservableProperty]
    public partial double Scale { get; set; }

    [ObservableProperty]
    public partial double Opacity { get; set; }

    [ObservableProperty]
    public partial string? SleepAfter { get; set; }

    [ObservableProperty]
    public partial bool TypingRate { get; set; }

    [ObservableProperty]
    public partial bool Sounds { get; set; }

    public string ScaleLabel => string.Create(CultureInfo.CurrentCulture, $"{Scale:0}%");

    public string OpacityLabel => string.Create(CultureInfo.CurrentCulture, $"{Opacity:0}%");

    public void Dispose() => _settings.Changed -= OnChanged;

    partial void OnVisibleChanged(bool value) => Save(p => p with { Visible = value });

    partial void OnCharacterChanged(string? value)
    {
        if (value is not null)
        {
            Save(p => p with { Character = value });
        }
    }

    partial void OnScaleChanged(double value)
    {
        OnPropertyChanged(nameof(ScaleLabel));
        Save(p => p with { ScalePercent = (int)value });
    }

    partial void OnOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(OpacityLabel));
        Save(p => p with { OpacityPercent = (int)value });
    }

    partial void OnSleepAfterChanged(string? value)
    {
        if (int.TryParse(value, CultureInfo.InvariantCulture, out var minutes))
        {
            Save(p => p with { SleepAfterMinutes = minutes });
        }
    }

    partial void OnTypingRateChanged(bool value) => Save(p => p with { TypingRateEnabled = value });

    partial void OnSoundsChanged(bool value) => Save(p => p with { Sounds = value });

    private void Save(Func<PetSettings, PetSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { Pet = change(s.Pet).Normalized() });
        }
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current));

    private void Apply(IsletSettings s)
    {
        _applying = true;
        var pet = s.Pet.Normalized();
        Visible = pet.Visible;
        Character = pet.Character;
        Scale = pet.ScalePercent;
        Opacity = pet.OpacityPercent;
        SleepAfter = pet.SleepAfterMinutes.ToString(CultureInfo.InvariantCulture);
        TypingRate = pet.TypingRateEnabled;
        Sounds = pet.Sounds;
        _applying = false;
    }
}
