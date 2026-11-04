using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Islet.App.Notifications;
using Islet.Core.Notifications;
using Islet.Core.Settings;

namespace Islet.App.Settings.Pages;

public sealed partial class NotificationsPage : Page, IDisposable
{
    private readonly NotificationsViewModel _viewModel;

    public NotificationsPage(ISettingsService settings, NotificationSounds sounds)
    {
        _viewModel = new NotificationsViewModel(settings, sounds);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();
}

/// <summary>A choice in a combo box: what it saves, and what it says.</summary>
public sealed record OptionItem(string Tag, string Label)
{
    public override string ToString() => Label;
}

public sealed record TemplateRow(string Name, string Detail)
{
    public string RemoveName => $"Remove template {Name}";

    public override string ToString() => $"{Name}, {Detail}";
}

/// <summary>One source's rule. Each change saves at once.</summary>
public sealed partial class SourceRuleRow : ObservableObject
{
    public const string ChooseFile = "file:choose";

    private readonly NotificationsViewModel _owner;
    private readonly bool _loading = true;

    public SourceRuleRow(NotificationsViewModel owner, string source, string name, SourceRule rule)
    {
        _owner = owner;
        Source = source;
        Name = name;
        Enabled = rule.Enabled;
        Priority = rule.Priority ?? string.Empty;
        SoundOptions = [.. BaseSounds(rule.Sound)];
        Sound = rule.Sound ?? string.Empty;
        Volume = rule.Volume;
        _loading = false;
    }

    public string Source { get; }

    public string Name { get; }

    public IReadOnlyList<OptionItem> PriorityOptions { get; } = Priorities;

    private static readonly IReadOnlyList<OptionItem> Priorities =
    [
        new(string.Empty, "As sent"),
        new("low", "Low"),
        new("normal", "Normal"),
        new("high", "High"),
        new("critical", "Critical"),
    ];

    public ObservableCollection<OptionItem> SoundOptions { get; }

    public string PriorityName => $"{Name} priority";

    public string SoundName => $"{Name} sound";

    public string VolumeName => $"{Name} volume";

    public string TestName => $"Test the {Name} sound";

    public string EnabledName => $"Show banners from {Name}";

    [ObservableProperty]
    public partial bool Enabled { get; set; }

    [ObservableProperty]
    public partial string? Priority { get; set; }

    [ObservableProperty]
    public partial string? Sound { get; set; }

    [ObservableProperty]
    public partial double Volume { get; set; }

    public SourceRule ToRule() => new()
    {
        Source = Source,
        Enabled = Enabled,
        Priority = string.IsNullOrEmpty(Priority) ? null : Priority,
        Sound = string.IsNullOrEmpty(Sound) ? null : Sound,
        Volume = (int)Math.Round(Volume),
    };

    /// <summary>The sound this source plays now: its rule, or what it normally sends.</summary>
    public string? Effective => Sound switch
    {
        null or "" => Source switch
        {
            "agent" => "done",
            "timer" => "timer",
            "music" or "network" or "usb" or "controls" => null,
            _ => NotificationPolicy.DefaultSound,
        },
        "none" => null,
        _ => Sound,
    };

    partial void OnEnabledChanged(bool value) => Save();

    partial void OnPriorityChanged(string? value) => Save();

    partial void OnVolumeChanged(double value) => Save();

    partial void OnSoundChanged(string? value)
    {
        if (_loading)
        {
            return;
        }

        if (value == ChooseFile)
        {
            var path = _owner.PickWav(Name);
            if (path is not null && SoundOptions.All(o => o.Tag != path))
            {
                // The option first, so the combo box can show the file once it's selected.
                SoundOptions.Insert(SoundOptions.Count - 1, new OptionItem(path, System.IO.Path.GetFileName(path)));
            }

            Sound = path ?? string.Empty;
            return;
        }

        Save();
    }

    [RelayCommand]
    private void Test() => _owner.Test(this);

    private void Save()
    {
        if (!_loading)
        {
            _owner.SaveRule(this);
        }
    }

    private static IEnumerable<OptionItem> BaseSounds(string? current)
    {
        yield return new OptionItem(string.Empty, "Its own");
        yield return new OptionItem("none", "No sound");
        foreach (var name in NotificationPolicy.BundledSounds)
        {
            yield return new OptionItem(name, char.ToUpperInvariant(name[0]) + name[1..]);
        }

        if (current is not null && !NotificationPolicy.BundledSounds.Contains(current) && current != "none")
        {
            yield return new OptionItem(current, System.IO.Path.GetFileName(current));
        }

        yield return new OptionItem(ChooseFile, "My .wav file…");
    }
}

/// <summary>Every change saves at once and applies live.</summary>
public sealed partial class NotificationsViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly NotificationSounds _sounds;
    private readonly bool _loading = true;

    public NotificationsViewModel(ISettingsService settings, NotificationSounds sounds)
    {
        _settings = settings;
        _sounds = sounds;
        var n = settings.Current.Notifications.Normalized();
        foreach (var (source, name) in NotificationPolicy.KnownSources)
        {
            Sources.Add(new SourceRuleRow(this, source, name, n.Rule(source)));
        }

        QuietEnabled = n.QuietHours.Enabled;
        QuietStart = n.QuietHours.Start;
        QuietEnd = n.QuietHours.End;
        MutedWords = string.Join(", ", n.MutedKeywords);
        IdleMode = n.IdleMessage.Mode.ToString();
        IdleText = n.IdleMessage.Mode == IdleMessageMode.Custom ? n.IdleMessage.CustomText : n.IdleMessage.GreetingName;
        ShowTemplates(n);
        _loading = false;
    }

    public ObservableCollection<SourceRuleRow> Sources { get; } = [];

    public ObservableCollection<TemplateRow> Templates { get; } = [];

    // Instance properties: a binding by name can't see static ones.
    public IReadOnlyList<string> Icons { get; } = NotifyCommand.Icons;

    [ObservableProperty]
    public partial bool QuietEnabled { get; set; }

    [ObservableProperty]
    public partial string QuietStart { get; set; } = "22:00";

    [ObservableProperty]
    public partial string QuietEnd { get; set; } = "07:00";

    [ObservableProperty]
    public partial string MutedWords { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? IdleMode { get; set; }

    [ObservableProperty]
    public partial string IdleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SoundStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TemplateName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TemplateTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? TemplateIcon { get; set; } = "bell";

    [ObservableProperty]
    public partial string? TemplatePriority { get; set; } = "normal";

    public string QuietLabel => !NotificationPolicy.TryParseTime(QuietStart, out var start) || !NotificationPolicy.TryParseTime(QuietEnd, out var end)
        ? "Type times like 22:00 and 07:00."
        : $"From {start:HH:mm} to {end:HH:mm}{(end <= start ? " the next morning" : string.Empty)}. Banners wait and show when quiet hours end.";

    public string IdleTextHint => IdleMode == nameof(IdleMessageMode.Custom) ? "Your words" : "Your name";

    public Visibility IdleTextVisibility => IdleMode is nameof(IdleMessageMode.Greeting) or nameof(IdleMessageMode.Custom) ? Visibility.Visible : Visibility.Collapsed;

    public void Dispose()
    {
        // The page holds no subscriptions; settings are saved as they change.
    }

    public void SaveRule(SourceRuleRow row)
    {
        var rule = row.ToRule();
        Save(n => n with { Sources = [.. n.Sources.Where(r => r.Source != rule.Source), rule] });
    }

    public void Test(SourceRuleRow row)
    {
        if (row.Effective is { } sound)
        {
            _sounds.Play(sound, (int)Math.Round(row.Volume));
            SoundStatus = $"Played the {row.Name} sound at {row.Volume:0}%.";
        }
        else
        {
            SoundStatus = $"{row.Name} plays no sound.";
        }
    }

    /// <summary>The owner picks their own .wav (at most 2 MB); null when cancelled or unsuitable.</summary>
    public string? PickWav(string source)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = $"A sound for {source}", Filter = "WAV sounds (*.wav)|*.wav", CheckFileExists = true };
        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        if (new System.IO.FileInfo(dialog.FileName).Length > NotificationSounds.MaxFileBytes)
        {
            SoundStatus = "That file is over 2 MB; pick a shorter sound.";
            return null;
        }

        return dialog.FileName;
    }

    partial void OnQuietEnabledChanged(bool value) => SaveQuiet();

    partial void OnQuietStartChanged(string value) => SaveQuiet();

    partial void OnQuietEndChanged(string value) => SaveQuiet();

    partial void OnMutedWordsChanged(string value) =>
        Save(n => n with { MutedKeywords = [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)] });

    partial void OnIdleModeChanged(string? value)
    {
        OnPropertyChanged(nameof(IdleTextHint));
        OnPropertyChanged(nameof(IdleTextVisibility));
        SaveIdle();
    }

    partial void OnIdleTextChanged(string value) => SaveIdle();

    [RelayCommand]
    private void AddTemplate()
    {
        var name = TemplateName.Trim();
        if (name.Length == 0 || name.Contains(' ', StringComparison.Ordinal))
        {
            SoundStatus = "A template needs a one-word name, e.g. deploy.";
            return;
        }

        var template = new NotifyTemplate { Name = name, Title = string.IsNullOrWhiteSpace(TemplateTitle) ? null : TemplateTitle.Trim(), Icon = TemplateIcon, Priority = TemplatePriority };
        Save(n => n with { Templates = [.. n.Templates.Where(t => !string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)), template] });
        TemplateName = string.Empty;
        TemplateTitle = string.Empty;
        ShowTemplates(_settings.Current.Notifications.Normalized());
    }

    [RelayCommand]
    private void RemoveTemplate(string? name)
    {
        Save(n => n with { Templates = [.. n.Templates.Where(t => !string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))] });
        ShowTemplates(_settings.Current.Notifications.Normalized());
    }

    private void ShowTemplates(NotificationSettings n)
    {
        Templates.Clear();
        foreach (var t in n.Templates)
        {
            Templates.Add(new TemplateRow(t.Name, $"{t.Title ?? "(the script's title)"} · {t.Icon ?? "bell"} · {t.Priority ?? "normal"}"));
        }
    }

    private void SaveQuiet()
    {
        OnPropertyChanged(nameof(QuietLabel));
        Save(n => n with { QuietHours = new QuietHours { Enabled = QuietEnabled, Start = QuietStart.Trim(), End = QuietEnd.Trim() } });
    }

    private void SaveIdle()
    {
        if (!Enum.TryParse<IdleMessageMode>(IdleMode, out var mode))
        {
            return;
        }

        Save(n => n with
        {
            IdleMessage = mode == IdleMessageMode.Custom
                ? n.IdleMessage with { Mode = mode, CustomText = IdleText }
                : n.IdleMessage with { Mode = mode, GreetingName = mode == IdleMessageMode.Greeting ? IdleText : n.IdleMessage.GreetingName },
        });
    }

    private void Save(Func<NotificationSettings, NotificationSettings> change)
    {
        if (!_loading)
        {
            _settings.Update(s => s with { Notifications = change(s.Notifications).Normalized() });
        }
    }
}
