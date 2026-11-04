using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Islet.App.Themes;
using Islet.App.Timers;
using Islet.Core.Timers;

namespace Islet.App.Island.Modes;

/// <summary>
/// ACT-02: the Timers page. Quick 5, 10 and 25 minute timers, a custom length, the running timers
/// (pause, +1 min, cancel) and a stopwatch with laps. It rebuilds only when the set of timers
/// changes; otherwise it updates the clocks in place. The stopwatch's tenths tick at 10 Hz only
/// while it runs and the page is on screen.
/// </summary>
public sealed class TimersPanel : StackPanel
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly TimerService _service;
    private readonly Dictionary<string, TextBlock> _clocks = [];
    private readonly DispatcherTimer _fast;

    // Made anew by every Build: an element can't join the new layout while the old one still holds it.
    private TextBlock _stopwatchClock = new();
    private IslandPalette? _p;
    private string _shape = string.Empty;
    private int _customMinutes = 15;

    public TimersPanel(TimerService service)
    {
        _service = service;
        AutomationProperties.SetName(this, "Timers");
        _fast = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
        _fast.Tick += (_, _) => _stopwatchClock.Text = TimerBoard.StopwatchClock(_service.State.Stopwatch.Elapsed(_service.Now));
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _service.Changed += OnChanged;
                Refresh();
            }
            else
            {
                _service.Changed -= OnChanged;
                _fast.Stop();
            }
        };
    }

    public void ApplyPalette(IslandPalette? palette)
    {
        if (palette is null || ReferenceEquals(palette, _p))
        {
            return;
        }

        _p = palette;
        _shape = string.Empty;
        Refresh();
    }

    private void OnChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        if (_p is null)
        {
            return;
        }

        var state = _service.State;
        // Rebuild only when timers come, go or pause; otherwise just move the clocks.
        var shape = string.Join(",", state.Timers.Select(t => $"{t.Id}:{t.Paused}")) + $"|{state.Stopwatch.Running}|{state.Stopwatch.Laps.Count}|{state.Stopwatch.Banked > TimeSpan.Zero}|{_customMinutes}";
        if (shape != _shape)
        {
            _shape = shape;
            Build(state);
        }

        var now = _service.Now;
        foreach (var timer in state.Timers)
        {
            if (_clocks.TryGetValue(timer.Id, out var clock))
            {
                clock.Text = TimerBoard.Clock(timer.Left(now));
            }
        }

        _stopwatchClock.Text = TimerBoard.StopwatchClock(state.Stopwatch.Elapsed(now));
        if (state.Stopwatch.Running && IsVisible)
        {
            _fast.Start();
        }
        else
        {
            _fast.Stop();
        }
    }

    private void Build(TimerBoardState state)
    {
        var p = _p!;
        Children.Clear();
        _clocks.Clear();

        // Quick picks on the left, the custom length on the right: one row.
        var top = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var quick = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var length in TimerBoard.Quick)
        {
            quick.Children.Add(Pill(TimerBoard.Format(length), p.Raised, p.TextPrimary, () => _service.StartTimer(length), $"Start a {TimerBoard.Format(length)} timer"));
        }

        top.Children.Add(quick);
        var custom = new StackPanel { Orientation = Orientation.Horizontal };
        custom.Children.Add(Icon("", "Shorter custom timer", () => SetCustom(_customMinutes <= 5 ? _customMinutes - 1 : _customMinutes - 5)));
        custom.Children.Add(new TextBlock { Text = $"{_customMinutes} min", FontFamily = TextFont, FontSize = 12, Foreground = p.TextPrimary, VerticalAlignment = VerticalAlignment.Center, MinWidth = 46, TextAlignment = TextAlignment.Center });
        custom.Children.Add(Icon("", "Longer custom timer", () => SetCustom(_customMinutes < 5 ? _customMinutes + 1 : _customMinutes + 5)));
        custom.Children.Add(Pill("Start", Frozen(p.Accent), Brushes.Black, () => _service.StartTimer(TimeSpan.FromMinutes(_customMinutes)), $"Start a {_customMinutes} minute timer"));
        Grid.SetColumn(custom, 1);
        top.Children.Add(custom);
        Children.Add(top);

        var list = new StackPanel();
        if (state.Timers.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = "No timers running. They keep going when the island closes or Islet restarts.", FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 4, 4, 8) });
        }

        foreach (var timer in state.Timers)
        {
            list.Children.Add(TimerRow(timer));
        }

        Children.Add(new ScrollViewer { Content = list, MaxHeight = 128, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

        var stopwatch = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        stopwatch.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stopwatch.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        left.Children.Add(new TextBlock { Text = "Stopwatch", FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary });
        _stopwatchClock = new TextBlock { FontFamily = DisplayFont, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Documents.Typography.SetNumeralAlignment(_stopwatchClock, FontNumeralAlignment.Tabular);
        left.Children.Add(_stopwatchClock);
        if (state.Stopwatch.Laps.Count > 0)
        {
            var laps = string.Join("   ", state.Stopwatch.Laps.Select((l, i) => (l, i)).TakeLast(3).Select(x => $"Lap {x.i + 1} {TimerBoard.StopwatchClock(x.l)}"));
            left.Children.Add(new TextBlock { Text = laps, FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis });
        }
        stopwatch.Children.Add(left);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var running = state.Stopwatch.Running;
        buttons.Children.Add(Pill(running ? "Stop" : "Start", running ? p.Raised : Frozen(p.Accent), running ? p.TextPrimary : Brushes.Black, _service.ToggleStopwatch, running ? "Stop the stopwatch" : "Start the stopwatch"));
        if (running)
        {
            buttons.Children.Add(Pill("Lap", p.Raised, p.TextPrimary, _service.Lap, "Lap"));
        }
        else if (state.Stopwatch.Elapsed(_service.Now) > TimeSpan.Zero)
        {
            buttons.Children.Add(Pill("Reset", p.Raised, p.TextPrimary, _service.ResetStopwatch, "Reset the stopwatch"));
        }

        Grid.SetColumn(buttons, 1);
        stopwatch.Children.Add(buttons);
        // Outlined like the timer rows, so its Raised buttons stand out from it.
        Children.Add(new Border { Child = stopwatch, BorderBrush = p.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 6, 6) });
    }

    private Border TimerRow(CountdownTimer timer)
    {
        var p = _p!;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = timer.Label + (timer.Paused ? " · paused" : string.Empty), FontFamily = TextFont, FontSize = 11, Foreground = p.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis });
        var clock = new TextBlock { FontFamily = DisplayFont, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = timer.Paused ? p.TextSecondary : p.TextPrimary, Text = TimerBoard.Clock(timer.Left(_service.Now)) };
        System.Windows.Documents.Typography.SetNumeralAlignment(clock, FontNumeralAlignment.Tabular);
        _clocks[timer.Id] = clock;
        text.Children.Add(clock);
        grid.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(timer.Paused
            ? Icon("", $"Resume {timer.Label}", () => _service.Resume(timer.Id))
            : Icon("", $"Pause {timer.Label}", () => _service.Pause(timer.Id)));
        buttons.Children.Add(Pill("+1 min", p.Raised, p.TextPrimary, () => _service.AddMinute(timer.Id), $"Add a minute to {timer.Label}"));
        buttons.Children.Add(Icon("", $"Cancel {timer.Label}", () => _service.Cancel(timer.Id)));
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);
        var border = new Border { Child = grid, Padding = new Thickness(8, 4, 6, 4), Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(10), BorderBrush = p.Stroke, BorderThickness = new Thickness(1) };
        AutomationProperties.SetName(border, $"{timer.Label}, {TimerBoard.Format(timer.Left(_service.Now))} left{(timer.Paused ? ", paused" : string.Empty)}");
        return border;
    }

    private void SetCustom(int minutes)
    {
        _customMinutes = Math.Clamp(minutes, 1, 180);
        Refresh();
    }

    private Button Icon(string glyph, string label, Action click)
    {
        var p = _p!;
        var button = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 11, Foreground = p.TextPrimary },
            Width = 26,
            Height = 24,
            Margin = new Thickness(2, 0, 2, 0),
            Padding = new Thickness(0),
            Template = IslandButtons.Rounded(p.Raised, 8),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => click();
        return button;
    }

    private static Button Pill(string label, Brush fill, Brush text, Action click, string name)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 11.5, Foreground = text },
            Height = 24,
            Margin = new Thickness(2, 0, 2, 0),
            Padding = new Thickness(10, 0, 10, 0),
            Template = IslandButtons.Rounded(fill, 10),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        AutomationProperties.SetName(button, name);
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
