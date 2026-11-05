using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.Core.Agents;
using Islet.Core.Agents.Hooks;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Settings.Pages;

public sealed partial class AgentsPage : Page, IDisposable
{
    private readonly AgentsViewModel _viewModel;
    private readonly HookConnector _connector;
    private readonly ILogger<AgentsPage> _logger;

    public AgentsPage(ISettingsService settings, HookConnector connector, AgentHistory history, ILogger<AgentsPage> logger)
    {
        _connector = connector;
        _logger = logger;
        _viewModel = new AgentsViewModel(settings, connector, history);
        DataContext = _viewModel;
        InitializeComponent();
    }

    public void Dispose() => _viewModel.Dispose();

    private async void OnConnectProject(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the project folder to connect" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            await ConnectAsync(HookConnector.ProjectSettingsPath(dialog.FolderName), HookScope.Project);
        }
    }

    private async void OnConnectUser(object sender, RoutedEventArgs e) =>
        await ConnectAsync(HookConnector.UserSettingsPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), HookScope.User);

    private void OnDisconnect(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ConnectionRow row })
        {
            try
            {
                var result = _connector.Disconnect(row.Connection);
                _viewModel.Status = result switch
                {
                    DisconnectResult.Restored => $"Disconnected. {row.Path} is back exactly as it was.",
                    DisconnectResult.Removed => $"Disconnected. The file changed since Islet connected, so only Islet's entries were removed from {row.Path}.",
                    _ => "Disconnected. Islet's entries were already gone.",
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                _logger.LogWarning(ex, "Disconnect failed");
                _viewModel.Status = $"Couldn't change {row.Path}: {ex.Message}";
            }

            _viewModel.Refresh();
        }
    }

    private async Task ConnectAsync(string target, HookScope scope)
    {
        try
        {
            var preview = _connector.Preview(target);
            if (!await ConfirmAsync(preview, scope))
            {
                return;
            }

            var connection = _connector.Connect(preview, scope);
            _viewModel.Status = connection.BackupPath is { } backup
                ? $"Connected. The original file is saved as {Path.GetFileName(backup)}."
                : "Connected. Islet created the file; Disconnect removes it again.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "Connect failed");
            _viewModel.Status = $"Couldn't connect: {ex.Message}";
        }

        _viewModel.Refresh();
    }

    /// <summary>The diff preview and consent: nothing is written unless the owner presses Connect.</summary>
    private async Task<bool> ConfirmAsync(HookPreview preview, HookScope scope)
    {
        var lines = new StackPanel();
        foreach (var line in preview.Diff)
        {
            lines.Children.Add(new TextBlock
            {
                Text = line.ToString(),
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 12,
                Foreground = line.Kind switch
                {
                    DiffKind.Added => new SolidColorBrush(Color.FromRgb(0x6C, 0xCB, 0x5F)),
                    DiffKind.Removed => new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4)),
                    _ => (Brush)FindResource("TextFillColorSecondaryBrush"),
                },
            });
        }

        var intro = scope == HookScope.User
            ? "This changes Claude Code's settings for every session. Islet saves a backup next to the file first."
            : "This changes Claude Code's settings for this project only.";
        var content = new StackPanel { Width = 560 };
        content.Children.Add(new TextBlock { Text = $"{intro}\n{preview.TargetPath}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        content.Children.Add(new ScrollViewer { Content = lines, MaxHeight = 360, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto });
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = scope == HookScope.User ? "Connect every Claude Code session?" : "Connect this project?",
            Content = content,
            PrimaryButtonText = "Connect",
            CloseButtonText = "Cancel",
            Owner = Window.GetWindow(this),
        };
        return await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }
}

public sealed record ConnectionRow(HookConnection Connection)
{
    public string Title => Connection.Scope == HookScope.User ? "Connected: every session" : $"Connected: {ProjectName}";

    public string Path => Connection.TargetPath;

    private string ProjectName => System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(Connection.TargetPath)) ?? Connection.TargetPath);
}

public sealed record HistoryRow(string When, string Project, string Text);

public sealed partial class AgentsViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly HookConnector _connector;
    private readonly AgentHistory _history;
    private bool _applying;

    public AgentsViewModel(ISettingsService settings, HookConnector connector, AgentHistory history)
    {
        _settings = settings;
        _connector = connector;
        _history = history;
        Apply(settings.Current);
        settings.Changed += OnChanged;
        Refresh();
    }

    public ObservableCollection<ConnectionRow> Connections { get; } = [];

    public ObservableCollection<HistoryRow> Results { get; } = [];

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial double TimeoutSeconds { get; set; }

    [ObservableProperty]
    public partial bool SoundOnDone { get; set; }

    [ObservableProperty]
    public partial bool SoundOnNeedsInput { get; set; }

    [ObservableProperty]
    public partial bool SoundOnError { get; set; }

    [ObservableProperty]
    public partial string? HistoryDays { get; set; }

    [ObservableProperty]
    public partial bool LimitWarnings { get; set; }

    [ObservableProperty]
    public partial string? DailyBudget { get; set; }

    [ObservableProperty]
    public partial string? WeeklyBudget { get; set; }

    [ObservableProperty]
    public partial string? Query { get; set; }

    public string TimeoutLabel => string.Create(CultureInfo.CurrentCulture, $"{TimeoutSeconds:0} seconds, then the terminal asks as usual");

    public void Dispose() => _settings.Changed -= OnChanged;

    public void Refresh()
    {
        Connections.Clear();
        foreach (var c in _connector.Connections)
        {
            Connections.Add(new ConnectionRow(c));
        }

        Search();
    }

    partial void OnTimeoutSecondsChanged(double value)
    {
        OnPropertyChanged(nameof(TimeoutLabel));
        Save(a => a with { DecisionTimeoutSeconds = (int)value });
    }

    partial void OnSoundOnDoneChanged(bool value) => Save(a => a with { SoundOnDone = value });

    partial void OnSoundOnNeedsInputChanged(bool value) => Save(a => a with { SoundOnNeedsInput = value });

    partial void OnSoundOnErrorChanged(bool value) => Save(a => a with { SoundOnError = value });

    partial void OnHistoryDaysChanged(string? value)
    {
        if (int.TryParse(value, CultureInfo.InvariantCulture, out var days))
        {
            Save(a => a with { HistoryDays = days });
        }
    }

    partial void OnLimitWarningsChanged(bool value) => Save(a => a with { LimitWarnings = value });

    partial void OnDailyBudgetChanged(string? value)
    {
        if (int.TryParse(value, CultureInfo.InvariantCulture, out var usd))
        {
            Save(a => a with { DailyBudgetUsd = usd });
        }
    }

    partial void OnWeeklyBudgetChanged(string? value)
    {
        if (int.TryParse(value, CultureInfo.InvariantCulture, out var usd))
        {
            Save(a => a with { WeeklyBudgetUsd = usd });
        }
    }

    partial void OnQueryChanged(string? value) => Search();

    private void Search()
    {
        Results.Clear();
        try
        {
            foreach (var entry in _history.Search(Query, limit: 100))
            {
                Results.Add(new HistoryRow(entry.At.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.CurrentCulture), entry.Project, entry.Summary ?? entry.Event));
            }
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            Status = "History isn't available right now.";
        }
    }

    private void Save(Func<AgentSettings, AgentSettings> change)
    {
        if (!_applying)
        {
            _settings.Update(s => s with { Agents = change(s.Agents).Normalized() });
        }
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() => Apply(e.Current));

    private void Apply(IsletSettings s)
    {
        _applying = true;
        var agents = s.Agents.Normalized();
        TimeoutSeconds = agents.DecisionTimeoutSeconds;
        SoundOnDone = agents.SoundOnDone;
        SoundOnNeedsInput = agents.SoundOnNeedsInput;
        SoundOnError = agents.SoundOnError;
        HistoryDays = agents.HistoryDays.ToString(CultureInfo.InvariantCulture);
        LimitWarnings = agents.LimitWarnings;
        DailyBudget = agents.DailyBudgetUsd.ToString(CultureInfo.InvariantCulture);
        WeeklyBudget = agents.WeeklyBudgetUsd.ToString(CultureInfo.InvariantCulture);
        _applying = false;
    }
}
