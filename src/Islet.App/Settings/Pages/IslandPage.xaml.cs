using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.Core.Island;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class IslandPage : Page, IDisposable
{
    private readonly IslandViewModel _viewModel;

    public IslandPage(ISettingsService settings)
    {
        _viewModel = new IslandViewModel(settings);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

public sealed record Option<T>(T Value, string Label);

/// <summary>Island settings (ISL-01…19, CUS-01/02/06/07/09). Every change applies live.</summary>
public sealed partial class IslandViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private bool _applying;

    public IslandViewModel(ISettingsService settings)
    {
        _settings = settings;
        Apply(settings.Current.Island);
        settings.Changed += OnChanged;
    }

    public IReadOnlyList<Option<IslandStyle>> Styles { get; } = [new(IslandStyle.Notch, "Notch"), new(IslandStyle.Capsule, "Capsule"), new(IslandStyle.Minimal, "Minimal")];

    public IReadOnlyList<Option<IslandEdge>> Edges { get; } = [new(IslandEdge.Top, "Top"), new(IslandEdge.Left, "Left"), new(IslandEdge.Right, "Right")];

    public IReadOnlyList<Option<IslandPlacement>> Placements { get; } =
        [new(IslandPlacement.MainDisplay, "Main display"), new(IslandPlacement.AllDisplays, "All displays"), new(IslandPlacement.FollowActiveWindow, "Follow active window")];

    public IReadOnlyList<Option<ThemeMode>> Themes { get; } = [new(ThemeMode.System, "Follow Windows"), new(ThemeMode.Dark, "Dark"), new(ThemeMode.Light, "Light")];

    public IReadOnlyList<Option<AccentSource>> Accents { get; } =
        [new(AccentSource.Default, "Monochrome"), new(AccentSource.Lagoon, "Lagoon teal"), new(AccentSource.Windows, "Windows accent"), new(AccentSource.Wallpaper, "From the wallpaper"), new(AccentSource.Custom, "Custom colour")];

    [ObservableProperty] public partial IslandStyle Style { get; set; }

    [ObservableProperty] public partial IslandEdge Edge { get; set; }

    [ObservableProperty] public partial IslandPlacement Placement { get; set; }

    [ObservableProperty] public partial ThemeMode Theme { get; set; }

    [ObservableProperty] public partial AccentSource Accent { get; set; }

    [ObservableProperty] public partial string CustomAccent { get; set; } = "#2FD3C0";

    [ObservableProperty] public partial double Opacity { get; set; }

    [ObservableProperty] public partial double HoverDelay { get; set; }

    [ObservableProperty] public partial double AutoCollapse { get; set; }

    [ObservableProperty] public partial bool HideInFullscreen { get; set; }

    [ObservableProperty] public partial bool MinimalWhenMaximized { get; set; }

    [ObservableProperty] public partial bool ReserveSpace { get; set; }

    [ObservableProperty] public partial bool TakeFocus { get; set; }

    [ObservableProperty] public partial bool MusicOn { get; set; }

    [ObservableProperty] public partial bool ControlsOn { get; set; }

    [ObservableProperty] public partial bool StatusOn { get; set; }

    [ObservableProperty] public partial bool CalendarOn { get; set; }

    public bool IsCustomAccent => Accent == AccentSource.Custom;

    public void Dispose() => _settings.Changed -= OnChanged;

    partial void OnStyleChanged(IslandStyle value) => Save(i => i with { Style = value });

    partial void OnEdgeChanged(IslandEdge value) => Save(i => i with { Edge = value });

    partial void OnPlacementChanged(IslandPlacement value) => Save(i => i with { Placement = value });

    partial void OnThemeChanged(ThemeMode value) => Save(i => i with { Theme = value });

    partial void OnAccentChanged(AccentSource value)
    {
        OnPropertyChanged(nameof(IsCustomAccent));
        Save(i => i with { Accent = value });
    }

    partial void OnCustomAccentChanged(string value)
    {
        // Only save complete #RRGGBB values while typing.
        if (value is { Length: 7 } && value[0] == '#' && int.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out _))
        {
            Save(i => i with { CustomAccent = value });
        }
    }

    partial void OnOpacityChanged(double value) => Save(i => i with { Opacity = (int)Math.Round(value) });

    partial void OnHoverDelayChanged(double value) => Save(i => i with { HoverDelayMs = (int)Math.Round(value / 10) * 10 });

    partial void OnAutoCollapseChanged(double value) => Save(i => i with { AutoCollapseSeconds = (int)Math.Round(value) });

    partial void OnHideInFullscreenChanged(bool value) => Save(i => i with { HideInFullscreen = value });

    partial void OnMinimalWhenMaximizedChanged(bool value) => Save(i => i with { MinimalWhenMaximized = value });

    partial void OnReserveSpaceChanged(bool value) => Save(i => i with { ReserveSpace = value });

    partial void OnTakeFocusChanged(bool value) => Save(i => i with { TakeFocusWithShortcut = value });

    partial void OnMusicOnChanged(bool value) => SaveModule("music", value);

    partial void OnControlsOnChanged(bool value) => SaveModule("controls", value);

    partial void OnStatusOnChanged(bool value) => SaveModule("status", value);

    partial void OnCalendarOnChanged(bool value) => SaveModule("calendar", value);

    private void SaveModule(string id, bool on) => Save(i =>
    {
        var off = i.DisabledModules.Where(m => m != id).ToList();
        if (!on)
        {
            off.Add(id);
        }

        return i with { DisabledModules = off };
    });

    private void Save(Func<IslandSettings, IslandSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { Island = change(s.Island) });
        }
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e) =>
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current.Island));

    private void Apply(IslandSettings i)
    {
        _applying = true;
        Style = i.Style;
        Edge = i.Edge;
        Placement = i.Placement == IslandPlacement.ChosenDisplay ? IslandPlacement.MainDisplay : i.Placement;
        Theme = i.Theme;
        Accent = i.Accent;
        CustomAccent = i.CustomAccent;
        Opacity = i.Opacity;
        HoverDelay = i.HoverDelayMs;
        AutoCollapse = i.AutoCollapseSeconds;
        HideInFullscreen = i.HideInFullscreen;
        MinimalWhenMaximized = i.MinimalWhenMaximized;
        ReserveSpace = i.ReserveSpace;
        TakeFocus = i.TakeFocusWithShortcut;
        MusicOn = !i.DisabledModules.Contains("music");
        ControlsOn = !i.DisabledModules.Contains("controls");
        StatusOn = !i.DisabledModules.Contains("status");
        CalendarOn = !i.DisabledModules.Contains("calendar");
        _applying = false;
    }
}
