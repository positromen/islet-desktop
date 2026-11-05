using System.Windows;
using System.Windows.Controls;
using Islet.App.Hosting;
using Islet.App.Island.Modes;
using Islet.App.Motion;
using Islet.App.Shell;
using Islet.App.Themes;
using Islet.Core.Activities;
using Islet.Core.Island;
using Islet.Core.Settings;
using Islet.Platform.Displays;
using Islet.Platform.Input;
using Islet.Platform.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Island;

/// <summary>What an <see cref="IslandInstance"/> needs from its owner.</summary>
internal interface IslandHost
{
    IslandSettings Settings { get; }

    IslandModuleSet Modules { get; }

    IslandPalette Palette { get; }

    RenderLoop RenderLoop { get; }

    bool ReducedMotion { get; }

    void OnStateChanged(IslandInstance instance, IslandState state, bool pinned);

    void SavePosition(string display, IslandPosition position);

    void ShowMenu(IslandInstance instance, bool pinned, Action togglePin);

    void OnSuppressionChanged(IslandInstance instance, IslandSuppression suppression);

    /// <summary>ISL-14: the artwork colour while music plays, else null.</summary>
    System.Windows.Media.Color? AmbientGlow { get; }

    /// <summary>The current track's cover for the Now playing banner, or null.</summary>
    Music.Artwork? Artwork { get; }

    /// <summary>The Claude usage ring beside the island: percent used and its tooltip, or (null, null).</summary>
    (double? Used, string? Tooltip) Usage { get; }

    void OnMiddleClick();

    /// <summary>TLS-22: whether the island takes a file drop now.</summary>
    bool AcceptsFiles { get; }

    void OnFilesDropped(IReadOnlyList<string> paths);

    void OnVolumeWheel(int delta, bool currentPlayerOnly);
}

/// <summary>
/// Plans which displays show an island (ISL-06), keeps one <see cref="IslandInstance"/> per display,
/// re-plans on hot-plug and DPI changes, and applies island settings live. UI thread only.
/// </summary>
public sealed class IslandController : IslandHost, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly AppInfo _info;
    private readonly MouseClickWatcher _clicks;
    private readonly ForegroundWatcher _foreground;
    private readonly AccentResolver _accents;
    private readonly IActivityEngine _activities;
    private readonly IslandModuleCatalog _catalog;
    private readonly Music.MusicService _music;
    private readonly Agents.ClaudeUsageService _usage;
    private readonly IShell _shell;
    private readonly ILogger<IslandController> _logger;
    private readonly Dictionary<string, IslandInstance> _instances = [];
    private IslandModuleSet? _modules;
    private string _modulesKey = "";
    private IslandEdge _edge;
    private bool _clickHookOn;
    private ForegroundInfo? _lastForeground;
    private readonly Power.PowerSaver _saver;

    public IslandController(ISettingsService settings, RenderLoop renderLoop, AppInfo info, MouseClickWatcher clicks, ForegroundWatcher foreground, AccentResolver accents, IActivityEngine activities, IslandModuleCatalog catalog, Music.MusicService music, IShell shell, Agents.ClaudeUsageService usage, Power.PowerSaver saver, ILogger<IslandController> logger)
    {
        _catalog = catalog;
        _saver = saver;
        _saver.Changed += (_, _) =>
        {
            foreach (var instance in _instances.Values)
            {
                instance.UpdateGlow();
            }
        };
        _usage = usage;
        _usage.Changed += (_, _) =>
        {
            foreach (var instance in _instances.Values)
            {
                instance.UpdateUsage();
            }
        };
        _music = music;
        _accents = accents;
        _activities = activities;
        _activities.Changed += (_, snapshot) => Application.Current.Dispatcher.BeginInvoke(() =>
        {
            foreach (var instance in _instances.Values)
            {
                instance.SetActivity(snapshot.Owner ?? snapshot.Ambient);
            }
        });
        _foreground = foreground;
        _foreground.Changed += (_, info) => Application.Current.Dispatcher.BeginInvoke(() => OnForeground(info));
        _settings = settings;
        RenderLoop = renderLoop;
        _info = info;
        _clicks = clicks;
        _shell = shell;
        _logger = logger;
    }

    public IslandSettings Settings => _settings.Current.Island;

    public RenderLoop RenderLoop { get; }

    public IslandPalette Palette { get; private set; } = IslandPalette.Resolve(new IslandSettings { Theme = Islet.Core.Island.ThemeMode.Dark }, IslandPalette.Mono);

    public bool ReducedMotion => _info.SafeMode || !SystemParameters.ClientAreaAnimation;

    IslandModuleSet IslandHost.Modules => _modules ?? throw new InvalidOperationException("Island not started.");

    /// <summary>The display of the active window; set by the foreground watcher (ISL-06 follow mode).</summary>
    public string? ActiveDisplay { get; set; }

    public int IslandCount => _instances.Count;

    /// <summary>True while at least one island is on screen (not hidden by the owner or a fullscreen app).</summary>
    public bool IsShowing => _instances.Values.Any(i => i.IsShowing);

    /// <summary>True while the pointer has an island peeking open.</summary>
    public bool IsPeeking => _instances.Values.Any(i => i.State == IslandState.Peek);

    public bool MusicEnabled => _modules?.Modules.Any(m => m.Id == "music") == true;

    /// <summary>Raised on the UI thread when <see cref="IsShowing"/> may have changed.</summary>
    public event EventHandler? ShowingChanged;

    /// <summary>Raised on the UI thread when an island springs to a new state, so a decision card can move clear of it.</summary>
    public event EventHandler? StateChanged;

    /// <summary>TLS-22: files dropped on an island (the App puts them on the shelf).</summary>
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;

    /// <summary>Set by the App: false while the shelf's own drag is under way.</summary>
    public Func<bool> FilesWelcome { get; set; } = () => false;

    bool IslandHost.AcceptsFiles => _modules?.Modules.Any(m => m.Id == "shelf") == true && FilesWelcome();

    void IslandHost.OnFilesDropped(IReadOnlyList<string> paths) => FilesDropped?.Invoke(this, paths);

    /// <summary>MUS-07: visualizer levels for every island; null hides the bars.</summary>
    public void SetBars(float[]? levels)
    {
        var color = _music.CurrentArtwork?.Accent ?? Palette.Accent;
        foreach (var instance in _instances.Values)
        {
            instance.SetBars(levels, color);
        }
    }

    public void Start()
    {
        _settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Apply();
    }

    /// <summary>Tray "Show island" / "Hide island".</summary>
    public void ToggleVisible() =>
        _settings.Update(s => s with { Island = s.Island with { Visible = !s.Island.Visible } });

    /// <summary>Ctrl+Alt+I: open or close the island on the display under the pointer (or the main one).</summary>
    public void ToggleFromShortcut()
    {
        if (!Settings.Visible)
        {
            _settings.Update(s => s with { Island = s.Island with { Visible = true } });
            Apply();
        }

        var pointerDisplay = Displays.UnderCursor()?.DeviceName;
        var target = (pointerDisplay is not null ? _instances.GetValueOrDefault(pointerDisplay) : null)
            ?? _instances.Values.FirstOrDefault();
        target?.ToggleFromShortcut(Settings.TakeFocusWithShortcut);
    }

    /// <summary>Expands the island (on the pointer's display) on one mode, e.g. "controls"; already open → just switches.</summary>
    public void Open(string moduleId, bool pin = false)
    {
        _modules?.Select(moduleId);
        var pointerDisplay = Displays.UnderCursor()?.DeviceName;
        var target = (pointerDisplay is not null ? _instances.GetValueOrDefault(pointerDisplay) : null) ?? _instances.Values.FirstOrDefault();
        if (target is null)
        {
            return;
        }

        if (pin)
        {
            target.SetPinnedOpen(true);
        }
        else if (target.State != IslandState.Expanded)
        {
            target.ToggleFromShortcut(takeFocus: false);
        }
    }

    /// <summary>Developer tools: closes (and unpins) every island.</summary>
    public void CloseAll()
    {
        foreach (var instance in _instances.Values)
        {
            instance.SetPinnedOpen(false);
        }
    }

    /// <summary>Where a decision card goes: the island on the display under the pointer, else the first one.</summary>
    public (DisplayInfo Display, IslandEdge Edge, double Extent)? CardAnchor()
    {
        var pointerDisplay = Displays.UnderCursor()?.DeviceName;
        var target = (pointerDisplay is not null ? _instances.GetValueOrDefault(pointerDisplay) : null)
            ?? _instances.Values.FirstOrDefault();
        return target is null ? null : (target.Display, target.Edge, target.Extent);
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        RemoveAll();
        _modules?.Dispose();
        _ = _foreground.UseAsync(this, on: false);
    }

    /// <summary>Re-plans displays (hot-plug, follow-active-window) and applies settings. Safe to call often.</summary>
    public void Apply()
    {
        var island = Settings;
        Palette = IslandPalette.Resolve(island, IslandPalette.Mono);
        EnsureModules(island);

        // Changing the edge rebuilds the windows (their size and shape orientation differ).
        if (island.Edge != _edge)
        {
            RemoveAll();
            _edge = island.Edge;
        }

        var displays = Displays.All();
        var wanted = IslandPlacementPlanner.DisplaysFor(island, displays, ActiveDisplay);
        foreach (var gone in _instances.Keys.Except(wanted.Select(d => d.DeviceName)).ToList())
        {
            _instances[gone].Dispose();
            _instances.Remove(gone);
            _logger.LogInformation("Island removed from {Display}", gone);
        }

        foreach (var display in wanted)
        {
            if (!_instances.TryGetValue(display.DeviceName, out var instance))
            {
                instance = new IslandInstance(this, display, island.Edge);
                _instances[display.DeviceName] = instance;
                _logger.LogInformation("Island on {Display} ({Edge}, scale {Scale})", display.DeviceName, island.Edge, display.Scale);
            }

            // Accent per display: with the wallpaper source each display takes its own colour (ISL-15).
            var palette = IslandPalette.Resolve(island, _accents.For(island, display, Palette.Surface));
            instance.Apply(display, island, palette);
            instance.SetActivity(_activities.Current.Owner ?? _activities.Current.Ambient);
            instance.SetSuppression(VisibilityRules.For(display.DeviceName, _lastForeground, island));
        }

        ShowingChanged?.Invoke(this, EventArgs.Empty);

        // A disabled feature does no work: the watcher runs only when a rule needs it.
        var needWatcher = island.Visible && (island.HideInFullscreen || island.MinimalWhenMaximized || island.Placement == IslandPlacement.FollowActiveWindow);
        _ = _foreground.UseAsync(this, needWatcher);
        if (!needWatcher)
        {
            _lastForeground = null;
        }
    }

    // PLT-20: no ambient glow on battery saver; an activity's own colour still shows (it means something).
    public System.Windows.Media.Color? AmbientGlow =>
        !_saver.Active && _music.Current is { IsPlaying: true } && _modules?.Modules.Any(m => m.Id == "music") == true ? _music.CurrentArtwork?.Accent : null;

    Music.Artwork? IslandHost.Artwork => _music.CurrentArtwork;

    (double? Used, string? Tooltip) IslandHost.Usage => Islet.Core.Agents.ClaudeUsage.Summary(_usage.Current, DateTimeOffset.UtcNow);

    void IslandHost.OnMiddleClick() => _ = _music.TogglePlayPauseAsync();

    /// <summary>MUS-20: 2% per wheel notch; the island shows the level as a short OSD activity.</summary>
    void IslandHost.OnVolumeWheel(int delta, bool currentPlayerOnly)
    {
        var step = Islet.Core.Controls.AudioDevices.WheelStep(delta, _settings.Current.Controls.Normalized().WheelStepPercent);
        string label;
        float? level;
        if (currentPlayerOnly && _music.Current is { } session)
        {
            level = Islet.Platform.Audio.Volume.ChangeApp(session.Id[..session.Id.LastIndexOf('#')], step);
            label = session.AppName;
        }
        else
        {
            level = Islet.Platform.Audio.Volume.ChangeMaster(step);
            label = "Volume";
        }

        if (level is not { } l)
        {
            return;
        }

        var percent = (int)Math.Round(l * 100);
        var glyph = percent == 0 ? "\uE74F" : percent < 34 ? "\uE993" : percent < 67 ? "\uE994" : "\uE995";
        _activities.Post(new ActivityRequest("volume", "volume", ActivityPriority.High, $"{label} {percent}%", null, glyph, null, TimeSpan.FromSeconds(1.5), CoalesceKey: "volume", Banner: new ActivityBanner(BannerKind.Volume, label, Trailing: $"{percent}", Level: l)));
    }

    void IslandHost.OnSuppressionChanged(IslandInstance instance, IslandSuppression suppression)
    {
        Application.Current.Dispatcher.BeginInvoke(() => ShowingChanged?.Invoke(this, EventArgs.Empty));
        LogSuppression(instance, suppression);
    }

    private void LogSuppression(IslandInstance instance, IslandSuppression suppression) =>
        _logger.LogInformation("Island on {Display}: {Suppression}", instance.DisplayName, suppression switch
        {
            IslandSuppression.Hidden => "hidden for a fullscreen app",
            IslandSuppression.Compact => "minimal for a maximized window",
            _ => "normal",
        });

    private void OnForeground(ForegroundInfo? info)
    {
        _lastForeground = info;
        if (Settings.Placement == IslandPlacement.FollowActiveWindow && info?.Display is { } display && display != ActiveDisplay && !info.IsOwnWindow)
        {
            ActiveDisplay = display;
            Apply();
            return;
        }

        foreach (var instance in _instances.Values)
        {
            instance.SetSuppression(VisibilityRules.For(instance.DisplayName, info, Settings));
        }
    }

    void IslandHost.OnStateChanged(IslandInstance instance, IslandState state, bool pinned)
    {
        _logger.LogDebug("Island {State}{Pinned} on {Display}", state, pinned ? " (pinned)" : string.Empty, instance.DisplayName);
        var anyExpanded = _instances.Values.Any(i => i.State == IslandState.Expanded);
        if (anyExpanded && !_clickHookOn)
        {
            _clickHookOn = true;
            _ = _clicks.StartAsync((x, y) => Application.Current.Dispatcher.BeginInvoke(() =>
            {
                foreach (var i in _instances.Values)
                {
                    i.OnGlobalClick(x, y);
                }
            }));
        }
        else if (!anyExpanded && _clickHookOn)
        {
            _clickHookOn = false;
            _ = _clicks.StopAsync();
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    void IslandHost.SavePosition(string display, IslandPosition position) =>
        _settings.Update(s => s with
        {
            Island = s.Island with
            {
                Positions = new Dictionary<string, IslandPosition>(s.Island.Positions) { [display] = position },
            },
        });

    void IslandHost.ShowMenu(IslandInstance instance, bool pinned, Action togglePin)
    {
        var island = Settings;
        var style = new MenuItem { Header = "Style" };
        foreach (var (value, label) in new[] { (IslandStyle.Notch, "Notch"), (IslandStyle.Capsule, "Capsule"), (IslandStyle.Minimal, "Minimal") })
        {
            style.Items.Add(Choice(label, island.Style == value, () => _settings.Update(s => s with { Island = s.Island with { Style = value } })));
        }

        var dock = new MenuItem { Header = "Dock" };
        foreach (var (value, label) in new[] { (IslandEdge.Top, "Top"), (IslandEdge.Left, "Left"), (IslandEdge.Right, "Right") })
        {
            dock.Items.Add(Choice(label, island.Edge == value, () => _settings.Update(s => s with { Island = s.Island with { Edge = value } })));
        }

        var pin = new MenuItem { Header = pinned ? "Unpin" : "Pin open" };
        pin.Click += (_, _) => togglePin();
        var settingsItem = new MenuItem { Header = "Open settings" };
        settingsItem.Click += (_, _) => _shell.ShowSettings();
        var hide = new MenuItem { Header = "Hide island" };
        hide.Click += (_, _) => ToggleVisible();

        var menu = new ContextMenu { PlacementTarget = instance.Window, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        menu.Items.Add(style);
        menu.Items.Add(dock);
        menu.Items.Add(pin);
        menu.Items.Add(new Separator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(hide);
        menu.IsOpen = true;
    }

    private void RemoveAll()
    {
        foreach (var instance in _instances.Values)
        {
            instance.Dispose();
        }

        _instances.Clear();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        // Mode switches and drags only save LastMode/Positions; those alone need no re-apply.
        var before = e.Previous.Island with { LastMode = string.Empty, Positions = e.Current.Island.Positions };
        if (before != e.Current.Island with { LastMode = string.Empty })
        {
            Application.Current.Dispatcher.BeginInvoke(Apply);
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Desktop = wallpaper changed; General/Color = theme or accent changed.
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color or UserPreferenceCategory.Desktop)
        {
            Application.Current.Dispatcher.BeginInvoke(Apply);
        }
    }

    // A display was added, removed or re-arranged, or scaling changed (ISL-06: re-place within 2 s).
    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        _logger.LogInformation("Displays changed; re-placing islands");
        Application.Current.Dispatcher.BeginInvoke(Apply);
    }

    /// <summary>CUS-09: modules are (re)built only when the disabled list changes; disabled ones aren't created.</summary>
    private void EnsureModules(IslandSettings island)
    {
        var key = string.Join(',', island.DisabledModules.Order(StringComparer.Ordinal)) + "|" + string.Join(',', island.ModuleOrder);
        if (_modules is not null && key == _modulesKey)
        {
            return;
        }

        RemoveAll();
        _modules?.Dispose();
        _modules = new IslandModuleSet(_catalog.Registrations, island.DisabledModules, island.LastMode, island.ModuleOrder);
        foreach (var live in _modules.Modules.OfType<IIslandModuleUpdates>())
        {
            live.Updated += (_, _) =>
            {
                foreach (var instance in _instances.Values)
                {
                    instance.OnModuleUpdated();
                }
            };
        }
        _modules.Switched += (_, direction) => OnModeSwitched(direction);
        _modulesKey = key;
        _logger.LogInformation("Island modules: {Modules}", string.Join(", ", _modules.Modules.Select(m => m.Id)));
    }

    private void OnModeSwitched(int direction)
    {
        if (_modules?.Current?.Id is not { } id)
        {
            return;
        }

        _settings.Update(s => s with { Island = s.Island with { LastMode = id } });
        foreach (var instance in _instances.Values)
        {
            instance.OnModeSwitched(direction);
        }

        _logger.LogDebug("Island mode {Mode}", id);
    }

    private static MenuItem Choice(string label, bool selected, Action choose)
    {
        var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = selected };
        item.Click += (_, _) => choose();
        return item;
    }
}
