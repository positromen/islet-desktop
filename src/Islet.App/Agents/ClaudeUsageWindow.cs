using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Islet.Core.Agents.Usage;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Islet.App.Agents;

/// <summary>
/// ANL-01/07/08/09: Claude Code usage. Today, 7 and 30 days as tiles; tokens or API-equivalent
/// cost per day as bars (hover one for the day); and the split by model and by project. Built when
/// opened, refreshed when new usage is read, dropped when closed.
/// </summary>
public sealed class ClaudeUsageWindow : FluentWindow
{
    private const int MaxRows = 6;

    private readonly UsageTracker _tracker;
    private readonly Brush _bar;
    private readonly Brush _barHover;
    private readonly List<Button> _rangeButtons = [];
    private readonly List<Button> _metricButtons = [];
    private readonly StackPanel _tiles = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
    private readonly Grid _days = new() { Height = 170 };
    private readonly Grid _dayAxis = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _dayScale = new() { FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
    private readonly StackPanel _models = new();
    private readonly StackPanel _projects = new();
    private int _range = 7;
    private bool _cost = true;

    public ClaudeUsageWindow(UsageTracker tracker)
    {
        _tracker = tracker;
        Title = "Islet Claude usage";
        Width = 880;
        Height = 660;
        MinWidth = 600;
        MinHeight = 520;
        ExtendsContentIntoTitleBar = true;
        WindowBackdropType = WindowBackdropType.Mica;
        WindowCornerPreference = WindowCornerPreference.Round;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // The dashboard's categorical slot 1, stepped for the theme (validated with the system dashboard).
        var light = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Light;
        _bar = Frozen(light ? "#2A78D6" : "#3987E5");
        _barHover = Frozen(light ? "#1D5FAF" : "#6AA6F0");
        Content = Build();
        Loaded += (_, _) => Show(_tracker.Summary);
        _tracker.Changed += OnChanged;
        Closed += (_, _) => _tracker.Changed -= OnChanged;
    }

    public static ClaudeUsageWindow? Shown { get; private set; }

    public static void Open(UsageTracker tracker)
    {
        if (Shown is { } open)
        {
            open.Activate();
            return;
        }

        var window = new ClaudeUsageWindow(tracker);
        Shown = window;
        window.Closed += (_, _) => Shown = null;
        window.Show();
    }

    /// <summary>Dev check: renders the window's content to a PNG (no focus or screen capture needed).</summary>
    public void SaveImage(string file)
    {
        if (Content is not FrameworkElement content || content.ActualWidth <= 0)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var context = backdrop.RenderOpen())
        {
            context.DrawRectangle(TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        }

        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(file);
        encoder.Save(stream);
    }

    private void OnChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Show(_tracker.Summary));

    private Grid Build()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(new TitleBar { Title = "Claude usage", Icon = new ImageIcon { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/islet.png")) } });

        var body = new DockPanel { Margin = new Thickness(20, 8, 20, 16), LastChildFill = true };
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Filters in one row above the charts: range, then what the bars measure.
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = true };
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        AutomationProperties.SetName(filters, "Range and measure");
        foreach (var days in new[] { 7, 30 })
        {
            var button = new Button { Content = $"{days} days", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 4, 12, 5), Tag = days };
            button.Click += (_, _) =>
            {
                _range = days;
                Show(_tracker.Summary);
            };
            _rangeButtons.Add(button);
            filters.Children.Add(button);
        }

        filters.Children.Add(new Border { Width = 1, Margin = new Thickness(12, 4, 6, 4) });
        foreach (var (label, cost) in new[] { ("Cost", true), ("Tokens", false) })
        {
            var button = new Button { Content = label, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 4, 12, 5), Tag = cost };
            button.Click += (_, _) =>
            {
                _cost = cost;
                Show(_tracker.Summary);
            };
            _metricButtons.Add(button);
            filters.Children.Add(button);
        }

        DockPanel.SetDock(filters, Dock.Right);
        header.Children.Add(filters);
        header.Children.Add(Text("Claude Code usage", 20, "TextFillColorPrimaryBrush", FontWeights.SemiBold));
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);

        DockPanel.SetDock(_tiles, Dock.Top);
        body.Children.Add(_tiles);

        var footer = Text("API-equivalent value at list prices, from Claude Code's own logs on this PC. On a subscription this isn't money spent.", 12, "TextFillColorTertiaryBrush");
        footer.Margin = new Thickness(0, 10, 0, 0);
        footer.TextWrapping = TextWrapping.Wrap;
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);

        var daily = new StackPanel();
        _dayScale.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
        daily.Children.Add(_dayScale);
        daily.Children.Add(_days);
        daily.Children.Add(_dayAxis);
        var dailyCard = Card("Per day", daily);
        DockPanel.SetDock(dailyCard, Dock.Top);
        body.Children.Add(dailyCard);

        var split = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        split.ColumnDefinitions.Add(new ColumnDefinition());
        split.ColumnDefinitions.Add(new ColumnDefinition());
        var models = Card("By model", _models);
        models.Margin = new Thickness(0, 0, 6, 0);
        var projects = Card("By project", _projects);
        projects.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(projects, 1);
        split.Children.Add(models);
        split.Children.Add(projects);
        body.Children.Add(split);
        return root;
    }

    private void Show(UsageSummary? summary)
    {
        foreach (var button in _rangeButtons)
        {
            button.Appearance = (int)button.Tag == _range ? ControlAppearance.Primary : ControlAppearance.Secondary;
        }

        foreach (var button in _metricButtons)
        {
            button.Appearance = (bool)button.Tag == _cost ? ControlAppearance.Primary : ControlAppearance.Secondary;
        }

        _tiles.Children.Clear();
        _days.Children.Clear();
        _days.ColumnDefinitions.Clear();
        _dayAxis.Children.Clear();
        _models.Children.Clear();
        _projects.Children.Clear();
        if (summary is null)
        {
            _tiles.Children.Add(Text("Reading Claude Code's logs…", 13, "TextFillColorSecondaryBrush"));
            return;
        }

        _tiles.Children.Add(Tile("Today", summary.Today));
        _tiles.Children.Add(Tile("Last 7 days", summary.Week));
        _tiles.Children.Add(Tile($"Last {summary.Days.Count} days", summary.Days.Aggregate(UsageTotals.Empty, (all, d) => all with { Tokens = all.Tokens + d.Totals.Tokens, Cost = all.Cost + d.Totals.Cost })));

        // The bars and both splits follow the range buttons.
        ShowDays([.. summary.Days.Skip(Math.Max(0, summary.Days.Count - _range))]);
        var week = _range == 7;
        Ranked(_models, [.. (week ? summary.WeekByModel : summary.ByModel).Select(m => (Short(m.Model), m.Totals))]);
        Ranked(_projects, [.. (week ? summary.WeekByProject : summary.ByProject).Select(p => (p.Project, p.Totals))]);
    }

    private void ShowDays(List<UsageDay> days)
    {
        var max = days.Select(d => Value(d.Totals)).DefaultIfEmpty(0).Max();
        _dayScale.Text = max <= 0 ? "No use in this range" : $"Peak {Format(max)}";
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var value = Value(day.Totals);
            _days.ColumnDefinitions.Add(new ColumnDefinition());

            // Proportional heights without measuring: the bar's row and the space above share the column.
            var column = new Grid { Margin = new Thickness(1, 0, 1, 0), Background = Brushes.Transparent };
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0, max - value), GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(value, GridUnitType.Star) });
            var bar = new Border { Background = _bar, CornerRadius = new CornerRadius(4, 4, 0, 0), MinHeight = value > 0 ? 2 : 0, MaxWidth = 44 };
            Grid.SetRow(bar, 1);
            column.Children.Add(bar);
            var date = day.Day.ToDateTime(TimeOnly.MinValue);
            var detail = $"{date.ToString("ddd d MMM", CultureInfo.CurrentCulture)}  ·  {UsageSummary.Tokens(day.Totals.Tokens)} tokens  ·  {UsageSummary.Money(day.Totals.Cost)}  ·  {day.Totals.Replies:N0} replies";
            column.ToolTip = detail;
            AutomationProperties.SetName(column, detail);
            column.MouseEnter += (_, _) => bar.Background = _barHover;
            column.MouseLeave += (_, _) => bar.Background = _bar;
            Grid.SetColumn(column, i);
            _days.Children.Add(column);
        }

        // Baseline under the bars, and the first, middle and last dates.
        var baseline = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
        baseline.SetResourceReference(Border.BackgroundProperty, "ControlStrokeColorDefaultBrush");
        Grid.SetColumnSpan(baseline, Math.Max(1, days.Count));
        _days.Children.Add(baseline);
        if (days.Count > 0)
        {
            foreach (var (index, alignment) in new[] { (0, HorizontalAlignment.Left), (days.Count / 2, HorizontalAlignment.Center), (days.Count - 1, HorizontalAlignment.Right) })
            {
                var label = Text(days[index].Day.ToDateTime(TimeOnly.MinValue).ToString("d MMM", CultureInfo.CurrentCulture), 11, "TextFillColorTertiaryBrush");
                label.HorizontalAlignment = alignment;
                _dayAxis.Children.Add(label);
            }
        }
    }

    // A ranked list: name, a bar for the share of the largest, and the value in text colour.
    private void Ranked(StackPanel panel, List<(string Name, UsageTotals Totals)> rows)
    {
        if (rows.Count == 0)
        {
            panel.Children.Add(Text("Nothing yet", 12, "TextFillColorSecondaryBrush"));
            return;
        }

        var shown = rows.Take(MaxRows).ToList();
        if (rows.Count > MaxRows)
        {
            var rest = rows.Skip(MaxRows).Aggregate(UsageTotals.Empty, (all, r) => all with { Tokens = all.Tokens + r.Totals.Tokens, Cost = all.Cost + r.Totals.Cost });
            shown.Add(($"{rows.Count - MaxRows} more", rest));
        }

        var max = shown.Max(r => Value(r.Totals));
        foreach (var (name, totals) in shown)
        {
            var value = Value(totals);
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
            var label = Text(name, 12.5, "TextFillColorPrimaryBrush");
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.ToolTip = name;
            row.Children.Add(label);

            var track = new Grid { Height = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(value, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, max - value), GridUnitType.Star) });
            track.Children.Add(new Border { Background = _bar, CornerRadius = new CornerRadius(0, 4, 4, 0), MinWidth = value > 0 ? 2 : 0 });
            Grid.SetColumn(track, 1);
            row.Children.Add(track);

            var amount = Text(Format(value), 12, "TextFillColorSecondaryBrush");
            amount.TextAlignment = TextAlignment.Right;
            System.Windows.Documents.Typography.SetNumeralAlignment(amount, FontNumeralAlignment.Tabular);
            Grid.SetColumn(amount, 2);
            row.Children.Add(amount);
            var detail = $"{name}: {UsageSummary.Tokens(totals.Tokens)} tokens, {UsageSummary.Money(totals.Cost)}";
            row.ToolTip = detail;
            AutomationProperties.SetName(row, detail);
            panel.Children.Add(row);
        }
    }

    private static Border Tile(string label, UsageTotals totals)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(label, 12, "TextFillColorSecondaryBrush"));
        var hero = Text(UsageSummary.Money(totals.Cost), 26, "TextFillColorPrimaryBrush", FontWeights.SemiBold);
        System.Windows.Documents.Typography.SetNumeralAlignment(hero, FontNumeralAlignment.Tabular);
        stack.Children.Add(hero);
        stack.Children.Add(Text($"{UsageSummary.Tokens(totals.Tokens)} tokens", 12, "TextFillColorSecondaryBrush"));
        var tile = Card(null, stack);
        tile.Width = 190;
        tile.Margin = new Thickness(0, 0, 12, 0);
        AutomationProperties.SetName(tile, $"{label}: {UsageSummary.Money(totals.Cost)}, {UsageSummary.Tokens(totals.Tokens)} tokens");
        return tile;
    }

    private double Value(UsageTotals totals) => _cost ? (double)totals.Cost : totals.Tokens;

    private string Format(double value) => _cost ? UsageSummary.Money((decimal)value) : UsageSummary.Tokens((long)value);

    // "claude-opus-5-5" → "Opus 5.5".
    private static string Short(string model)
    {
        var parts = model.Replace("claude-", string.Empty, StringComparison.OrdinalIgnoreCase).Split('-');
        if (parts.Length == 0 || parts[0].Length == 0)
        {
            return model;
        }

        var name = char.ToUpperInvariant(parts[0][0]) + parts[0][1..];
        var version = string.Join('.', parts.Skip(1).TakeWhile(p => p.Length <= 2 && p.All(char.IsAsciiDigit)));
        return version.Length > 0 ? $"{name} {version}" : model;
    }

    private static Border Card(string? title, UIElement content)
    {
        var stack = new StackPanel();
        if (title is not null)
        {
            var heading = Text(title, 14, "TextFillColorPrimaryBrush", FontWeights.SemiBold);
            heading.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(heading);
        }

        stack.Children.Add(content);
        var border = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 12), Child = stack };
        border.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        if (title is not null)
        {
            AutomationProperties.SetName(border, title);
        }

        return border;
    }

    private static TextBlock Text(string text, double size, string brush, FontWeight? weight = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    private static SolidColorBrush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
