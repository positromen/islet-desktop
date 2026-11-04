using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Islet.Core.History;
using Islet.Core.Notifications;
using Microsoft.Data.Sqlite;

namespace Islet.App.Settings.Pages;

public sealed partial class HistoryPage : Page
{
    public HistoryPage(ActivityHistory history)
    {
        DataContext = new HistoryViewModel(history);
        InitializeComponent();
    }
}

public sealed record HistoryListRow(string When, string Source, string Title, string? Detail)
{
    public string Spoken => $"{When}, {Source}: {Title}{(Detail is null ? string.Empty : $", {Detail}")}";

    // A list item's automation name is its ToString(): screen readers read this, not the record dump.
    public override string ToString() => Spoken;
}

/// <summary>Searches as you type; the newest 200 lines.</summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    private static readonly Dictionary<string, string> SourceNames = NotificationPolicy.KnownSources.ToDictionary(s => s.Source, s => s.Name, StringComparer.Ordinal);

    private readonly ActivityHistory _history;

    public HistoryViewModel(ActivityHistory history)
    {
        _history = history;
        Search();
    }

    public ObservableCollection<HistoryListRow> Results { get; } = [];

    [ObservableProperty]
    public partial string? Query { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    partial void OnQueryChanged(string? value) => Search();

    private void Search()
    {
        Results.Clear();
        try
        {
            foreach (var item in _history.Search(Query))
            {
                Results.Add(new HistoryListRow(
                    item.At.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.CurrentCulture),
                    SourceNames.GetValueOrDefault(item.Source, item.Source),
                    item.Title,
                    item.Detail));
            }

            Status = Results.Count == 0
                ? string.IsNullOrWhiteSpace(Query) ? "Nothing yet. Banners and agent activity appear here as they happen." : "Nothing matches."
                : Results.Count == 1 ? "1 line" : $"{Results.Count} lines";
        }
        catch (SqliteException)
        {
            Status = "History isn't available right now.";
        }
    }
}
