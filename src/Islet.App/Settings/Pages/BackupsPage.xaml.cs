using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Islet.App.Backups;
using Islet.Core.Storage;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxResult = System.Windows.MessageBoxResult;
using TextBlock = Wpf.Ui.Controls.TextBlock;

namespace Islet.App.Settings.Pages;

/// <summary>PLT-15: every backup with its date, size and which settings differ from now; restore or delete.</summary>
public sealed partial class BackupsPage : Page
{
    private readonly BackupService _backups;

    public BackupsPage(BackupService backups)
    {
        _backups = backups;
        InitializeComponent();
        Loaded += (_, _) => Build();
    }

    private void Build()
    {
        Rows.Children.Clear();
        var all = _backups.Store.List();
        if (all.Count == 0)
        {
            Rows.Children.Add(new TextBlock { Text = "No backups yet. The first daily one is taken half a minute after Islet starts.", TextWrapping = TextWrapping.Wrap });
            return;
        }

        foreach (var backup in all)
        {
            var differs = _backups.Store.SettingsDifferences(backup);
            var detail = $"{backup.Reason} · {Size(backup.Bytes)} · "
                + (differs.Count == 0 ? "settings same as now" : "settings differ in: " + string.Join(", ", differs.Select(SectionName)));
            var header = new StackPanel();
            header.Children.Add(new TextBlock { Text = backup.Taken.ToLocalTime().ToString("dddd d MMM yyyy, HH:mm", CultureInfo.CurrentCulture), FontTypography = FontTypography.Body });
            header.Children.Add(new TextBlock { Text = detail, FontTypography = FontTypography.Caption, TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorSecondaryBrush") });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var restore = new Button { Content = "Restore" };
            System.Windows.Automation.AutomationProperties.SetName(restore, $"Restore the backup from {backup.Taken.ToLocalTime():g}");
            restore.Click += async (_, _) => await RestoreAsync(backup);
            var delete = new Button { Content = "Delete", Margin = new Thickness(6, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(delete, $"Delete the backup from {backup.Taken.ToLocalTime():g}");
            delete.Click += (_, _) =>
            {
                _backups.Store.Delete(backup);
                Build();
            };
            buttons.Children.Add(restore);
            buttons.Children.Add(delete);
            Rows.Children.Add(new CardControl { Header = header, Content = buttons, Margin = new Thickness(0, 0, 0, 4) });
        }
    }

    // Event handler (async void allowed).
    private async void OnBackUpNow(object sender, RoutedEventArgs e)
    {
        BackUpNow.IsEnabled = false;
        try
        {
            var backup = await _backups.CreateAsync("manual");
            Show($"Saved ({Size(backup.Bytes)}).");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Show($"Couldn't back up: {ex.Message}");
        }
        finally
        {
            BackUpNow.IsEnabled = true;
            Build();
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        var folder = System.IO.Path.Combine(Core.IsletPaths.ForCurrentUser().Backups, "snapshots");
        System.IO.Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = false })?.Dispose();
    }

    private async Task RestoreAsync(BackupInfo backup)
    {
        var when = backup.Taken.ToLocalTime().ToString("dddd d MMM, HH:mm", CultureInfo.CurrentCulture);
        var answer = MessageBox.Show(
            $"Put your settings, clipboard history, shelf and other Islet data back as they were on {when}?\n\nIslet saves a copy of now first, then restarts.",
            "Restore backup",
            MessageBoxButton.OKCancel,
            System.Windows.MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            await _backups.RestoreAndRestartAsync(backup);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Show($"Couldn't restore: {ex.Message}");
        }
    }

    private void Show(string text)
    {
        Note.Text = text;
        Note.Visibility = Visibility.Visible;
    }

    private static string SectionName(string key) => key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..];

    private static string Size(long bytes) => bytes >= 1024 * 1024
        ? string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024d / 1024d:0.0} MB")
        : string.Create(CultureInfo.CurrentCulture, $"{Math.Max(1, bytes / 1024)} KB");
}
