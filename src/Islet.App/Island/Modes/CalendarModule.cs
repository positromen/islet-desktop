using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Islet.App.Calendar;
using Islet.App.Shell;
using Islet.App.Themes;
using Islet.Core.Calendar;
using Islet.Core.Island;
using Microsoft.Data.Sqlite;

namespace Islet.App.Island.Modes;

/// <summary>CAL-01/03/04: the Calendar mode: today's agenda with Join buttons, and a mini month.</summary>
public sealed class CalendarModule : IIslandModule, IIslandModuleUpdates, IDisposable
{
    private readonly CalendarService _calendar;
    private readonly Timers.TimerService _timers;
    private readonly IShell _shell;
    private string _peek = "No calendar yet";

    public CalendarModule(CalendarService calendar, Timers.TimerService timers, IShell shell)
    {
        _calendar = calendar;
        _timers = timers;
        _shell = shell;
        _calendar.Changed += OnChanged;
        _ = RefreshPeekAsync();
    }

    public event EventHandler? Updated;

    public string Id => "calendar";

    public string Title => "Calendar";

    public string Glyph => "";

    public int Order => 5;

    public double ExpandedHeight => 350;

    public string PeekSummary => _peek;

    public object CreateExpandedView() => new CalendarView(_calendar, _timers, _shell);

    public void Activate()
    {
        // The view loads the agenda while it's on screen.
    }

    public void Deactivate()
    {
        // Nothing runs per activation; the calendar service lives on its own.
    }

    public void Dispose() => _calendar.Changed -= OnChanged;

    private void OnChanged(object? sender, EventArgs e) => _ = RefreshPeekAsync();

    private async Task RefreshPeekAsync()
    {
        var now = DateTimeOffset.Now;
        try
        {
            var items = await _calendar.RangeAsync(now, AgendaItem.Midnight(DateOnly.FromDateTime(now.DateTime).AddDays(1), CalendarService.Zone)).ConfigureAwait(true);
            var next = items.FirstOrDefault(i => !i.AllDay && i.End > now);
            _peek = next is not null ? $"{next.Title} · {next.Start.ToLocalTime():t}"
                : _calendar.Feeds.Count == 0 ? "No calendar yet"
                : "Nothing else today";
        }
        catch (SqliteException)
        {
            _peek = "Calendar";
        }

        Updated?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// The expanded Calendar view. Three pages: Today (the agenda, the event under way highlighted,
/// Join where a meeting link exists), Month (six weeks with event dots; a click shows that day) and
/// Timers (ACT-02).
/// While on screen it refreshes every 30 s so "now" stays right; hidden, it does nothing.
/// </summary>
public sealed class CalendarView : StackPanel, IPaletteAware
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly CalendarService _calendar;
    private readonly IShell _shell;
    private readonly TimersPanel _timers;
    private readonly TextBlock _heading = new() { FontFamily = TextFont, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ContentControl _body = new() { Focusable = false };
    private readonly DispatcherTimer _tick;
    private IslandPalette? _p;
    private CalendarPage _page;
    private DateOnly _shownMonth;
    private DateOnly _selected;
    private IReadOnlyList<AgendaItem> _items = [];

    public CalendarView(CalendarService calendar, Timers.TimerService timers, IShell shell)
    {
        _calendar = calendar;
        _shell = shell;
        _timers = new TimersPanel(timers);
        Margin = new Thickness(4, 8, 4, 0);
        AutomationProperties.SetName(this, "Calendar");
        var today = Today();
        _selected = today;
        _shownMonth = new DateOnly(today.Year, today.Month, 1);
        var header = new Grid { Margin = new Thickness(2, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_heading);
        Grid.SetColumn(_chips, 1);
        header.Children.Add(_chips);
        Children.Add(header);
        Children.Add(_body);

        _tick = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(30) };
        _tick.Tick += (_, _) => Render();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _tick.Start();
                _ = LoadAsync();
            }
            else
            {
                _tick.Stop();
            }
        };
        Loaded += (_, _) => _calendar.Changed += OnChanged;
        Unloaded += (_, _) =>
        {
            _calendar.Changed -= OnChanged;
            _tick.Stop();
        };
    }

    public void ApplyPalette(IslandPalette palette)
    {
        _p = palette;
        _heading.Foreground = palette.TextPrimary;
        _ = LoadAsync();
    }

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);

    private void OnChanged(object? sender, EventArgs e)
    {
        if (IsVisible)
        {
            _ = LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        if (_p is null)
        {
            return;
        }

        // The six-week grid of the shown month covers Today as well when it's this month.
        var days = MonthGrid.Days(_shownMonth.Year, _shownMonth.Month, FirstDay);
        var from = Midnight(days[0] < Today() ? days[0] : Today());
        var to = Midnight((days[^1] > Today() ? days[^1] : Today()).AddDays(1));
        try
        {
            _items = await _calendar.RangeAsync(from, to).ConfigureAwait(true);
        }
        catch (SqliteException)
        {
            _items = [];
        }

        Render();
    }

    private static DayOfWeek FirstDay => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    private static DateTimeOffset Midnight(DateOnly day) => AgendaItem.Midnight(day, CalendarService.Zone);

    private void Render()
    {
        if (_p is null)
        {
            return;
        }

        _chips.Children.Clear();
        if (_page == CalendarPage.Month)
        {
            // Month arrows sit by the month name, so the weekday row lines up with the grid.
            _chips.Children.Add(IconButton("", "Previous month", () => ShowMonth(-1)));
            _chips.Children.Add(IconButton("", "Next month", () => ShowMonth(1)));
        }

        _chips.Children.Add(Chip("Today", _page == CalendarPage.Today, () => SetPage(CalendarPage.Today)));
        _chips.Children.Add(Chip("Month", _page == CalendarPage.Month, () => SetPage(CalendarPage.Month)));
        _chips.Children.Add(Chip("Timers", _page == CalendarPage.Timers, () => SetPage(CalendarPage.Timers)));
        switch (_page)
        {
            case CalendarPage.Month:
                RenderMonth();
                break;
            case CalendarPage.Timers:
                _heading.Text = "Timers";
                _timers.ApplyPalette(_p);
                _body.Content = _timers;
                break;
            default:
                RenderToday();
                break;
        }
    }

    private void SetPage(CalendarPage page)
    {
        _page = page;
        if (page == CalendarPage.Today)
        {
            var today = Today();
            _shownMonth = new DateOnly(today.Year, today.Month, 1);
            _selected = today;
        }

        _ = LoadAsync();
    }

    private void RenderToday()
    {
        var today = Today();
        _heading.Text = DateTime.Now.ToString("dddd d MMMM", CultureInfo.CurrentCulture);
        var list = new StackPanel();
        var items = MonthGrid.On(today, _items, CalendarService.Zone);
        if (items.Count == 0)
        {
            list.Children.Add(Empty());
        }
        else
        {
            foreach (var item in items)
            {
                list.Children.Add(Row(item, highlight: !item.AllDay && item.Start <= DateTimeOffset.Now && item.End > DateTimeOffset.Now));
            }
        }

        _body.Content = new ScrollViewer { Content = list, MaxHeight = 262, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    private StackPanel Empty()
    {
        var p = _p!;
        var panel = new StackPanel { Margin = new Thickness(2, 18, 2, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var noFeeds = _calendar.Feeds.Count == 0 && _items.Count == 0;
        panel.Children.Add(new TextBlock { Text = noFeeds ? "No calendar yet" : "Nothing else today", FontFamily = TextFont, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
        var next = _items.FirstOrDefault(i => i.Start > DateTimeOffset.Now);
        var line = noFeeds ? "Add your Google or Outlook calendar's secret iCal address in settings."
            : next is not null ? $"Next: {next.Start.ToLocalTime():ddd d MMM} · {next.Title}"
            : "No events in the next few weeks.";
        panel.Children.Add(new TextBlock { Text = line, FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 300 });
        if (noFeeds)
        {
            var add = Pill("Add a calendar", p.Raised, p.TextPrimary, () => _shell.ShowSettings(typeof(Settings.Pages.CalendarPage)));
            add.Margin = new Thickness(0, 12, 0, 0);
            add.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(add);
        }

        return panel;
    }

    private Border Row(AgendaItem item, bool highlight)
    {
        var p = _p!;
        var past = !item.AllDay && item.End <= DateTimeOffset.Now;
        var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var when = item.AllDay ? "All day" : item.Start.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
        grid.Children.Add(new TextBlock { Text = when, FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        var bar = new Rectangle { Width = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = FeedBrush(item.FeedId), Margin = new Thickness(0, 3, 0, 3) };
        Grid.SetColumn(bar, 1);
        grid.Children.Add(bar);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = item.Title, FontFamily = TextFont, FontSize = 13, Foreground = past ? p.TextSecondary : p.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
        // The start is in the time column; the line below says when it ends and where.
        var where = item.Location is { } place && item.Join is null ? place : item.Join?.Service;
        var detail = item.AllDay ? where : $"until {item.End.ToLocalTime():t}" + (where is null ? string.Empty : $" · {where}");
        if (detail is not null)
        {
            text.Children.Add(new TextBlock { Text = detail, FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis });
        }

        Grid.SetColumn(text, 2);
        grid.Children.Add(text);
        if (item.Join is { } join && !past)
        {
            var accent = Frozen(p.Accent);
            var button = Pill("Join", accent, Brushes.Black, () => Join(join));
            AutomationProperties.SetName(button, $"Join {item.Title} on {join.Service}");
            button.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(button, 3);
            grid.Children.Add(button);
        }

        var border = new Border { Child = grid, Padding = new Thickness(8, 5, 6, 5), CornerRadius = new CornerRadius(10), Background = highlight ? p.Raised : Brushes.Transparent };
        AutomationProperties.SetName(border, $"{when}, {item.Title}{(item.Location is { } l ? $", {l}" : string.Empty)}{(highlight ? ", now" : string.Empty)}");
        return border;
    }

    private void RenderMonth()
    {
        var p = _p!;
        _heading.Text = _shownMonth.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        var panel = new StackPanel();

        var names = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 2) };
        var dayNames = CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;
        for (var i = 0; i < 7; i++)
        {
            names.Children.Add(new TextBlock { Text = dayNames[((int)FirstDay + i) % 7], FontFamily = TextFont, FontSize = 10.5, Foreground = p.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center });
        }

        panel.Children.Add(names);

        var grid = new UniformGrid { Columns = 7, Rows = 6 };
        foreach (var day in MonthGrid.Days(_shownMonth.Year, _shownMonth.Month, FirstDay))
        {
            grid.Children.Add(DayCell(day));
        }

        panel.Children.Add(grid);
        var selected = MonthGrid.On(_selected, _items, CalendarService.Zone);
        var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (selected.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = $"{_selected.ToDateTime(TimeOnly.MinValue):ddd d MMM}: nothing", FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, Margin = new Thickness(8, 2, 0, 0) });
        }
        else
        {
            foreach (var item in selected.Take(2))
            {
                list.Children.Add(Row(item, highlight: false));
            }

            if (selected.Count > 2)
            {
                list.Children.Add(new TextBlock { Text = $"and {selected.Count - 2} more", FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary, Margin = new Thickness(8, 0, 0, 0) });
            }
        }

        panel.Children.Add(list);
        _body.Content = panel;
    }

    private Button DayCell(DateOnly day)
    {
        var p = _p!;
        var inMonth = day.Month == _shownMonth.Month;
        var isToday = day == Today();
        var isSelected = day == _selected;
        var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(new TextBlock
        {
            Text = day.Day.ToString(CultureInfo.CurrentCulture),
            FontFamily = TextFont,
            FontSize = 12,
            FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
            Foreground = isSelected ? Brushes.Black : inMonth ? p.TextPrimary : p.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 4, Margin = new Thickness(0, 1, 0, 0) };
        var feeds = MonthGrid.Dots(day, _items, CalendarService.Zone);
        foreach (var feed in feeds)
        {
            dots.Children.Add(new Ellipse { Width = 4, Height = 4, Margin = new Thickness(1, 0, 1, 0), Fill = isSelected ? Brushes.Black : FeedBrush(feed) });
        }

        content.Children.Add(dots);
        var fill = isSelected ? Frozen(p.Accent) : isToday ? p.Raised : Brushes.Transparent;
        // A fixed size: the button style otherwise shrinks the highlight to the digits.
        var button = new Button { Content = content, Width = 34, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(0), Margin = new Thickness(0, 1, 0, 1), Template = IslandButtons.Rounded(fill, 8), Cursor = System.Windows.Input.Cursors.Hand };
        var count = MonthGrid.On(day, _items, CalendarService.Zone).Count;
        AutomationProperties.SetName(button, $"{day.ToDateTime(TimeOnly.MinValue):dddd d MMMM}, {(count == 0 ? "no events" : count == 1 ? "1 event" : $"{count} events")}{(isToday ? ", today" : string.Empty)}");
        button.Click += (_, _) =>
        {
            _selected = day;
            if (day.Month != _shownMonth.Month)
            {
                _shownMonth = new DateOnly(day.Year, day.Month, 1);
                _ = LoadAsync();
            }
            else
            {
                Render();
            }
        };
        return button;
    }

    private void ShowMonth(int step)
    {
        _shownMonth = _shownMonth.AddMonths(step);
        _selected = _shownMonth.Year == Today().Year && _shownMonth.Month == Today().Month ? Today() : _shownMonth;
        _ = LoadAsync();
    }

    private SolidColorBrush FeedBrush(string? feedId)
    {
        var p = _p!;
        var color = feedId is null ? p.Accent : IslandPalette.ParseColor(_calendar.Feeds.FirstOrDefault(f => f.Id == feedId)?.Color, p.Accent);
        return Frozen(color);
    }

    private static void Join(JoinLink join)
    {
        // Only https links on Meet, Teams or Zoom's own domains get here (JoinLinks).
        Process.Start(new ProcessStartInfo(join.Url.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        Serilog.Log.Information("Calendar: Join opened ({Service})", join.Service);
    }

    private Button Chip(string label, bool on, Action click)
    {
        var p = _p!;
        var button = Pill(label, on ? Frozen(p.Accent) : p.Raised, on ? Brushes.Black : p.TextPrimary, click);
        button.Margin = new Thickness(4, 0, 0, 0);
        AutomationProperties.SetItemStatus(button, on ? "Selected" : string.Empty);
        return button;
    }

    private Button IconButton(string glyph, string label, Action click)
    {
        var p = _p!;
        var button = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 11, Foreground = p.TextPrimary },
            Width = 26,
            Height = 22,
            Padding = new Thickness(0),
            Template = IslandButtons.Rounded(p.Raised, 8),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => click();
        return button;
    }

    private static Button Pill(string label, Brush fill, Brush text, Action click)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 11.5, Foreground = text },
            Padding = new Thickness(11, 3, 11, 3),
            Template = IslandButtons.Rounded(fill, 10),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => click();
        return button;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

internal enum CalendarPage
{
    Today,
    Month,
    Timers,
}
