using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Islet.Core.SystemStatus;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-15: the system dashboard. CPU, GPU, memory and network over the last hour, 6 hours or day,
/// from the per-minute history. Built when opened and dropped when closed (DashboardService), so a
/// closed dashboard costs nothing.
/// </summary>
public sealed class DashboardWindow : FluentWindow
{
    private static readonly (string Label, TimeSpan Span)[] Ranges =
    [
        ("1 hour", TimeSpan.FromHours(1)),
        ("6 hours", TimeSpan.FromHours(6)),
        ("24 hours", TimeSpan.FromHours(24)),
    ];

    private readonly SystemHistory _history;
    private readonly HistoryRecorder _recorder;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly List<Card> _cards = [];
    private readonly List<Button> _rangeButtons = [];
    private readonly TextBlock _empty = new() { Text = "History fills in while Islet runs, one point a minute.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Brush _first;
    private readonly Brush _second;
    private TimeSpan _range = TimeSpan.FromHours(1);
    private IReadOnlyList<MinuteRow> _rows = [];
    private bool _loading;

    public DashboardWindow(SystemHistory history, HistoryRecorder recorder, TimeProvider time, ILogger logger)
    {
        _history = history;
        _recorder = recorder;
        _time = time;
        _logger = logger;
        Title = "Islet system dashboard";
        Width = 920;
        Height = 640;
        MinWidth = 560;
        MinHeight = 460;
        ExtendsContentIntoTitleBar = true;
        WindowBackdropType = WindowBackdropType.Mica;
        WindowCornerPreference = WindowCornerPreference.Round;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // Categorical slots 1 and 2, stepped for the theme (validated: CVD dE 26.8 on dark).
        var light = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Light;
        _first = Frozen(light ? "#2A78D6" : "#3987E5");
        _second = Frozen(light ? "#EB6834" : "#D95926");

        Content = Build();
        _recorder.Recorded += OnRecorded;
        Loaded += (_, _) => _ = LoadAsync();
        Closed += (_, _) => _recorder.Recorded -= OnRecorded;
    }

    private Grid Build()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(new TitleBar { Title = "System dashboard", Icon = new ImageIcon { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/islet.png")) } });

        var body = new Grid { Margin = new Thickness(20, 8, 20, 16) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Filters in one row above the charts.
        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = new TextBlock { Text = "System performance", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        header.Children.Add(heading);
        var ranges = new StackPanel { Orientation = Orientation.Horizontal };
        AutomationProperties.SetName(ranges, "Time range");
        foreach (var (label, span) in Ranges)
        {
            var button = new Button { Content = label, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 4, 12, 5), Tag = span };
            button.Click += (_, _) => SetRange(span);
            _rangeButtons.Add(button);
            ranges.Children.Add(button);
        }

        Grid.SetColumn(ranges, 1);
        header.Children.Add(ranges);
        body.Children.Add(header);

        _empty.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        Grid.SetRow(_empty, 1);
        body.Children.Add(_empty);

        var grid = new UniformGrid { Rows = 2, Columns = 2 };
        Grid.SetRow(grid, 2);
        body.Children.Add(grid);
        _cards.Add(new Card("CPU", r => r.Cpu, null, Percent, this));
        _cards.Add(new Card("GPU", r => r.Gpu, null, Percent, this));
        _cards.Add(new Card("Memory", r => r.Memory, null, Percent, this));
        _cards.Add(new Card("Network", r => r.Download, r => r.Upload, Rate, this));
        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i].Root;
            card.Margin = new Thickness(i % 2 == 0 ? 0 : 6, i < 2 ? 0 : 6, i % 2 == 0 ? 6 : 0, i < 2 ? 6 : 0);
            grid.Children.Add(card);
        }

        var footer = new TextBlock { Text = "One averaged reading a minute, kept for 24 hours. Hover a chart to read a minute.", FontSize = 12, Margin = new Thickness(0, 10, 0, 0) };
        footer.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
        Grid.SetRow(footer, 3);
        body.Children.Add(footer);
        PaintRanges();
        return root;
    }

    private void SetRange(TimeSpan range)
    {
        _range = range;
        PaintRanges();
        _ = LoadAsync();
    }

    private void PaintRanges()
    {
        foreach (var button in _rangeButtons)
        {
            var on = (TimeSpan)button.Tag == _range;
            button.Appearance = on ? ControlAppearance.Primary : ControlAppearance.Secondary;
            AutomationProperties.SetItemStatus(button, on ? "Selected" : string.Empty);
        }
    }

    private void OnRecorded(object? sender, MinuteRow row) => Dispatcher.BeginInvoke(() => _ = LoadAsync());

    private async Task LoadAsync()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        try
        {
            var since = _time.GetUtcNow() - _range;
            _rows = await Task.Run(() => _history.Since(since)).ConfigureAwait(true);
        }
        catch (SqliteException ex)
        {
            _logger.LogWarning(ex, "Dashboard history read failed");
            _rows = [];
        }
        finally
        {
            _loading = false;
        }

        ShowRows();
    }

    private void ShowRows()
    {
        var to = _time.GetUtcNow();
        var from = to - _range;
        _empty.Visibility = _rows.Count < 2 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var card in _cards)
        {
            card.Show(_rows, from, to);
        }
    }

    private static string Percent(double value) => string.Create(CultureInfo.CurrentCulture, $"{value:0}%");

    private static string Rate(double value) => Metrics.Rate(value);

    private static SolidColorBrush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    /// <summary>One chart card: title, readout (average and peak, or the hovered minute), the chart and its scale.</summary>
    private sealed class Card
    {
        private readonly string _title;
        private readonly Func<MinuteRow, double?> _value;
        private readonly Func<MinuteRow, double?>? _second;
        private readonly Func<double, string> _format;
        private readonly DashboardWindow _owner;
        private readonly TextBlock _readout = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _scale = new() { FontSize = 11, Margin = new Thickness(0, 0, 0, 2) };
        private readonly TextBlock _start = new() { FontSize = 11 };
        private readonly TextBlock _end = new() { FontSize = 11, Text = "now", HorizontalAlignment = HorizontalAlignment.Right };
        private readonly LineChart _chart = new() { Margin = new Thickness(0, 2, 0, 4), ClipToBounds = false };
        private IReadOnlyList<MinuteRow> _rows = [];
        private TimeSpan _range;

        public Card(string title, Func<MinuteRow, double?> value, Func<MinuteRow, double?>? second, Func<double, string> format, DashboardWindow owner)
        {
            _title = title;
            _value = value;
            _second = second;
            _format = format;
            _owner = owner;
            Root = Build();
            _chart.Hovered += (_, row) => Readout(row);
        }

        public Border Root { get; }

        public void Show(IReadOnlyList<MinuteRow> rows, DateTimeOffset from, DateTimeOffset to)
        {
            _rows = rows;
            _range = to - from;
            var peak = Math.Max(HistoryChart.Stats(rows, _value)?.Peak ?? 0, _second is null ? 0 : HistoryChart.Stats(rows, _second)?.Peak ?? 0);
            var max = _second is null ? 100 : HistoryChart.NiceMax(peak);
            _scale.Text = _format(max);
            _start.Text = from.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
            var lines = _second is null
                ? new[] { new ChartLine(_value, _owner._first, Fill: true) }
                : [new ChartLine(_value, _owner._first, Fill: false), new ChartLine(_second, _owner._second, Fill: false)];
            _chart.Show(rows, from, to, max, lines);
            Readout(null);
        }

        private Border Build()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var title = new TextBlock { Text = _title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 12, 0) };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            top.Children.Add(title);
            _readout.TextAlignment = TextAlignment.Right;
            System.Windows.Documents.Typography.SetNumeralAlignment(_readout, FontNumeralAlignment.Tabular);
            _readout.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            Grid.SetColumn(_readout, 1);
            top.Children.Add(_readout);
            grid.Children.Add(top);

            // The scale label on the left; for two lines, a legend on the right (identity never by colour alone).
            var scaleRow = new DockPanel();
            _scale.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
            if (_second is not null)
            {
                var legend = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(legend, Dock.Right);
                legend.Children.Add(Swatch(_owner._first, "Download"));
                legend.Children.Add(Swatch(_owner._second, "Upload"));
                scaleRow.Children.Add(legend);
            }

            scaleRow.Children.Add(_scale);
            Grid.SetRow(scaleRow, 1);
            grid.Children.Add(scaleRow);

            _chart.SetResourceReference(LineChart.GuideBrushProperty, "ControlStrokeColorDefaultBrush");
            _chart.SetResourceReference(LineChart.SurfaceBrushProperty, "ApplicationBackgroundBrush");
            AutomationProperties.SetName(_chart, $"{_title} history chart");
            Grid.SetRow(_chart, 2);
            grid.Children.Add(_chart);

            var axis = new Grid();
            _start.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
            _end.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
            axis.Children.Add(_start);
            axis.Children.Add(_end);
            Grid.SetRow(axis, 3);
            grid.Children.Add(axis);

            var border = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 10), Child = grid };
            border.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
            AutomationProperties.SetName(border, _title);
            return border;
        }

        private static StackPanel Swatch(Brush colour, string label)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
            item.Children.Add(new System.Windows.Shapes.Rectangle { Width = 12, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = colour, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 5, 0) });
            var text = new TextBlock { Text = label, FontSize = 11 };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            item.Children.Add(text);
            return item;
        }

        private void Readout(MinuteRow? hovered)
        {
            if (hovered is not null)
            {
                var at = hovered.Minute.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
                _readout.Text = _second is null
                    ? $"{at}  ·  {(_value(hovered) is { } v ? _format(v) : "no reading")}"
                    : $"{at}  ·  ↓ {_format(_value(hovered) ?? 0)}  ↑ {_format(_second(hovered) ?? 0)}";
            }
            else if (HistoryChart.Stats(_rows, _value) is { } stats)
            {
                var range = _range.TotalHours >= 24 ? "day" : _range.TotalHours >= 2 ? $"{_range.TotalHours:0} h" : "hour";
                _readout.Text = $"Average {_format(stats.Average)}  ·  Peak {_format(stats.Peak)}  (last {range})";
            }
            else
            {
                _readout.Text = _title == "GPU" && _rows.Count > 0 ? "No GPU readings" : string.Empty;
            }

            AutomationProperties.SetHelpText(Root, _readout.Text);
        }
    }
}
