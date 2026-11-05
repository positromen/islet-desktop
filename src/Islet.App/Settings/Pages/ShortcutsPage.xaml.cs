using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Islet.Core.Capabilities;
using Islet.Core.Input;
using Islet.Core.Settings;
using Islet.Platform.Input;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = Wpf.Ui.Controls.TextBlock;

namespace Islet.App.Settings.Pages;

/// <summary>
/// CUS-11: change, reset or turn off each global shortcut. While a chord is being recorded Islet's own
/// shortcuts are let go (so pressing one records it instead of running it), then registered again.
/// </summary>
public sealed partial class ShortcutsPage : Page
{
    private static readonly HashSet<Key> ModifierKeys =
    [
        Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift, Key.LWin, Key.RWin, Key.System,
    ];

    private readonly ISettingsService _settings;
    private readonly GlobalHotkeys _hotkeys;
    private readonly ICapabilityRegistry _registry;
    private ShortcutDefinition? _recording;

    public ShortcutsPage(ISettingsService settings, GlobalHotkeys hotkeys, ICapabilityRegistry registry)
    {
        _settings = settings;
        _hotkeys = hotkeys;
        _registry = registry;
        InitializeComponent();
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => Build();
        Unloaded += (_, _) => _ = StopRecordingAsync();
    }

    private static App Islet => (App)Application.Current;

    private void Build()
    {
        Rows.Children.Clear();
        var chosen = _settings.Current.Shortcuts.Chords;
        foreach (var shortcut in Shortcuts.All.Where(s => !s.DeveloperOnly || Hosting.AppInfo.IsDebugBuild))
        {
            var chord = Shortcuts.Effective(shortcut, chosen);
            var status = _recording == shortcut ? "Press the new keys… (Esc cancels)"
                : chord is null ? "Off"
                : _registry.Get(shortcut.Id) is { State: CapabilityState.Unavailable, Reason: { } why } ? why
                : chord == shortcut.Default ? "Default" : $"Changed (default {shortcut.Default})";
            var header = new StackPanel();
            header.Children.Add(new TextBlock { Text = shortcut.Label, FontTypography = FontTypography.Body });
            header.Children.Add(new TextBlock { Text = status, FontTypography = FontTypography.Caption, TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorSecondaryBrush") });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var change = new Button
            {
                Content = _recording == shortcut ? "Recording…" : chord?.ToString() ?? "Set",
                MinWidth = 150,
                Appearance = _recording == shortcut ? ControlAppearance.Primary : ControlAppearance.Secondary,
            };
            System.Windows.Automation.AutomationProperties.SetName(change, $"Change shortcut for {shortcut.Label}");
            change.Click += async (_, _) => await StartRecordingAsync(shortcut);
            var reset = new Button { Content = "Reset", Margin = new Thickness(6, 0, 0, 0), IsEnabled = chord != shortcut.Default };
            reset.Click += async (_, _) => await SaveAsync(shortcut, null);
            var off = new Button { Content = "Off", Margin = new Thickness(6, 0, 0, 0), IsEnabled = chord is not null };
            off.Click += async (_, _) => await SaveAsync(shortcut, string.Empty);
            buttons.Children.Add(change);
            buttons.Children.Add(reset);
            buttons.Children.Add(off);
            Rows.Children.Add(new CardControl { Header = header, Content = buttons, Margin = new Thickness(0, 0, 0, 4) });
        }
    }

    private async Task StartRecordingAsync(ShortcutDefinition shortcut)
    {
        Note.Visibility = Visibility.Collapsed;
        _recording = shortcut;
        await _hotkeys.UnregisterAllAsync();
        Build();
        Focus();
    }

    private async Task StopRecordingAsync()
    {
        if (_recording is null)
        {
            return;
        }

        _recording = null;
        await Islet.RegisterShortcutsAsync();
        if (IsLoaded)
        {
            Build();
        }
    }

    private async void OnKey(object sender, KeyEventArgs e)
    {
        if (_recording is not { } shortcut)
        {
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            await StopRecordingAsync();
            return;
        }

        if (ModifierKeys.Contains(key))
        {
            return; // Wait for the main key.
        }

        var modifiers = KeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            modifiers |= KeyModifiers.Control;
        }

        if (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt))
        {
            modifiers |= KeyModifiers.Alt;
        }

        if (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))
        {
            modifiers |= KeyModifiers.Shift;
        }

        if (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Windows))
        {
            modifiers |= KeyModifiers.Windows;
        }

        var chord = new KeyChord(modifiers, KeyInterop.VirtualKeyFromKey(key));
        if (!RoundTrips(chord))
        {
            Show("Use a letter, a number, an F-key or Space with Ctrl, Alt or Win.");
            return;
        }

        if (Shortcuts.Problem(shortcut.Id, chord, _settings.Current.Shortcuts.Chords) is { } problem)
        {
            Show(problem);
            return;
        }

        if (!await _hotkeys.IsFreeAsync(chord))
        {
            Show($"{chord} is taken by another app on this PC. Try another.");
            return;
        }

        await SaveAsync(shortcut, chord.ToString());
    }

    // The chord must survive being saved as text and read back (Parse knows letters, digits, F-keys and Space).
    private static bool RoundTrips(KeyChord chord)
    {
        try
        {
            return KeyChord.Parse(chord.ToString()) == chord;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Saves a chord ("" = off, null = back to the default) and registers every shortcut again.</summary>
    private async Task SaveAsync(ShortcutDefinition shortcut, string? chord)
    {
        _settings.Update(s =>
        {
            var chords = new Dictionary<string, string>(s.Shortcuts.Chords, StringComparer.Ordinal);
            if (chord is null)
            {
                chords.Remove(shortcut.Id);
            }
            else
            {
                chords[shortcut.Id] = chord;
            }

            return s with { Shortcuts = new ShortcutSettings { Chords = chords } };
        });
        Note.Visibility = Visibility.Collapsed;
        _recording = null;
        await Islet.RegisterShortcutsAsync();
        Build();
    }

    private void Show(string problem)
    {
        Note.Text = problem;
        Note.Visibility = Visibility.Visible;
    }
}
