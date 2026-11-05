using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.Core.Island;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class IslandPage : Page, IDisposable
{
    private readonly IslandViewModel _viewModel;

    private readonly ISettingsService _settings;

    public IslandPage(ISettingsService settings)
    {
        _settings = settings;
        _viewModel = new IslandViewModel(settings);
        DataContext = _viewModel;
        InitializeComponent();
        Loaded += (_, _) => BuildTabs();
    }

    // CUS-08 / CUS-09: every tab with show or hide and up or down; the island follows at once.
    private void BuildTabs()
    {
        TabRows.Children.Clear();
        var island = _settings.Current.Island;
        var tabs = IslandTabs.Ordered(island.ModuleOrder);
        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var shown = !island.DisabledModules.Contains(tab.Id, StringComparer.OrdinalIgnoreCase);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var up = new Wpf.Ui.Controls.Button { Content = "\u2191", IsEnabled = i > 0, Margin = new System.Windows.Thickness(0, 0, 4, 0) };
            System.Windows.Automation.AutomationProperties.SetName(up, $"Move {tab.Title} left");
            up.Click += (_, _) => Change(s => s with { ModuleOrder = IslandTabs.Move(s.ModuleOrder, tab.Id, -1) });
            var down = new Wpf.Ui.Controls.Button { Content = "\u2193", IsEnabled = i < tabs.Count - 1, Margin = new System.Windows.Thickness(0, 0, 12, 0) };
            System.Windows.Automation.AutomationProperties.SetName(down, $"Move {tab.Title} right");
            down.Click += (_, _) => Change(s => s with { ModuleOrder = IslandTabs.Move(s.ModuleOrder, tab.Id, +1) });
            var toggle = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = shown };
            System.Windows.Automation.AutomationProperties.SetName(toggle, $"Show the {tab.Title} tab");
            toggle.Click += (_, _) => Change(s => s with { DisabledModules = IslandTabs.SetVisible(s.DisabledModules, tab.Id, toggle.IsChecked == true) });
            buttons.Children.Add(up);
            buttons.Children.Add(down);
            buttons.Children.Add(toggle);
            TabRows.Children.Add(new Wpf.Ui.Controls.CardControl
            {
                Header = new Wpf.Ui.Controls.TextBlock { Text = shown ? tab.Title : $"{tab.Title} (hidden)" },
                Content = buttons,
                Margin = new System.Windows.Thickness(0, 0, 0, 4),
            });
        }
    }

    private void Change(Func<IslandSettings, IslandSettings> change)
    {
        _settings.Update(s => s with { Island = change(s.Island) });
        BuildTabs();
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
        _applying = false;
    }
}
