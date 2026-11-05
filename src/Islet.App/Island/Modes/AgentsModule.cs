using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Islet.App.Agents;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Agents;
using Islet.Core.Agents.Usage;
using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>AGT-05: the Agents mode — every running agent session with what it's doing now.</summary>
public sealed class AgentsModule : IIslandModule, IIslandModuleUpdates, IDisposable
{
    private readonly AgentHub _hub;
    private readonly ClaudeUsageService _usage;
    private readonly UsageTracker _tokens;

    public AgentsModule(AgentHub hub, ClaudeUsageService usage, UsageTracker tokens)
    {
        _hub = hub;
        _usage = usage;
        _tokens = tokens;
        _hub.Changed += OnChanged;
    }

    public event EventHandler? Updated;

    public string Id => "agents";

    public string Title => "Agents";

    public string Glyph => "";

    public int Order => 2;

    // The prototype's limits block adds a row under the sessions.
    public double ExpandedHeight => (_usage.Current?.Ring is null ? 220 : 256) + (_tokens.Summary is null ? 0 : 24);

    public string PeekSummary => _hub.Sessions.Count switch
    {
        0 => "No agents running",
        1 => $"{_hub.Sessions[0].Project}: {_hub.Sessions[0].Action}",
        var n => $"{n} sessions",
    };

    public object CreateExpandedView() => new AgentsView(_hub, _usage, _tokens);

    public void Activate()
    {
        // The view refreshes itself while on screen.
    }

    public void Deactivate()
    {
        // Nothing to stop; events arrive from the bridge either way.
    }

    public void Dispose() => _hub.Changed -= OnChanged;

    private void OnChanged(object? sender, EventArgs e) => Updated?.Invoke(this, EventArgs.Empty);
}

/// <summary>Session rows: state dot, project, current action, elapsed. Click a row → its terminal.</summary>
public sealed class AgentsView : StackPanel, IPaletteAware
{
    private const int MaxRows = 4;
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    private readonly AgentHub _hub;
    private readonly ClaudeUsageService _usage;
    private readonly UsageTracker _tokens;
    private readonly DispatcherTimer _timer;
    private IslandPalette? _palette;

    public AgentsView(AgentHub hub, ClaudeUsageService usage, UsageTracker tokens)
    {
        _hub = hub;
        _usage = usage;
        _tokens = tokens;
        Margin = new Thickness(4, 10, 4, 0);
        _timer = UiTimers.Create(TimeSpan.FromSeconds(1), (_, _) => Rebuild(), Dispatcher);
        Loaded += (_, _) =>
        {
            _hub.Changed += OnChanged;
            UiTimers.Start(_timer);
            Rebuild();
        };
        Unloaded += (_, _) =>
        {
            _hub.Changed -= OnChanged;
            UiTimers.Stop(_timer);
        };
    }

    public void ApplyPalette(IslandPalette palette)
    {
        _palette = palette;
        Rebuild();
    }

    private void OnChanged(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        if (_palette is not { } p)
        {
            return;
        }

        Children.Clear();
        var sessions = _hub.Sessions;
        if (sessions.Count == 0)
        {
            VerticalAlignment = VerticalAlignment.Center;
            Children.Add(new TextBlock { Text = "No agents running", FontFamily = DisplayFont, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
            Children.Add(new TextBlock { Text = "Connect Claude Code in settings to see its work here.", FontFamily = TextFont, FontSize = 13, Foreground = p.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            AddLimits(p);
            return;
        }

        VerticalAlignment = VerticalAlignment.Top;
        foreach (var session in sessions.Take(MaxRows))
        {
            Children.Add(Row(session, p));
        }

        if (sessions.Count > MaxRows)
        {
            Children.Add(new TextBlock { Text = $"{sessions.Count - MaxRows} more", FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, Margin = new Thickness(20, 4, 0, 0) });
        }

        AddLimits(p);
    }

    // The prototype's limits block: "5-hour limit  38% used · resets in 2h 14m" over a thin bar, and the weekly one.
    private void AddLimits(IslandPalette p)
    {
        if (_usage.Current is not { } usage)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var block = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (label, window) in new (string, UsageWindow?)[] { ("5-hour limit", usage.FiveHour), ("Weekly limit", usage.SevenDay) })
        {
            if (window is null)
            {
                continue;
            }

            var head = new DockPanel { Margin = new Thickness(0, block.Children.Count == 0 ? 0 : 8, 0, 6) };
            var detail = new TextBlock { Text = ClaudeUsage.Describe(window, now), FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary };
            DockPanel.SetDock(detail, Dock.Right);
            head.Children.Add(detail);
            head.Children.Add(new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary });
            block.Children.Add(head);
            var bar = new Grid { Height = 5 };
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = LimitTrack });
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = window.UsedPercent >= 90 ? Frozen(0xFF, 0x4D, 0x4F) : window.UsedPercent >= 75 ? Frozen(0xFF, 0xB0, 0x20) : p.TextPrimary, HorizontalAlignment = HorizontalAlignment.Left, Width = double.NaN });
            bar.SizeChanged += (_, e) => ((Border)bar.Children[1]).Width = e.NewSize.Width * Math.Clamp(window.UsedPercent / 100, 0, 1);
            block.Children.Add(bar);
        }

        // AGT-20/21/22: Claude Code tokens and their API-equivalent value (not money spent on a subscription).
        if (_tokens.Summary is { } summary)
        {
            var line = new TextBlock
            {
                Text = $"Today {UsageSummary.Tokens(summary.Today.Tokens)} tokens · {UsageSummary.Money(summary.Today.Cost)}   ·   7 days {UsageSummary.Money(summary.Week.Cost)}",
                FontFamily = TextFont,
                FontSize = 12,
                Foreground = p.TextSecondary,
                Margin = new Thickness(0, block.Children.Count == 0 ? 0 : 10, 0, 0),
                ToolTip = $"API-equivalent at list prices as of {_tokens.Prices.AsOf}, from Claude Code's own logs on this PC. On a subscription this isn't money spent. Click for charts.",
                Cursor = Cursors.Hand,
            };
            line.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true; // Not a click on the island itself.
                ((App)Application.Current).OpenUsage();
            };
            block.Children.Add(line);
        }

        if (block.Children.Count == 0)
        {
            return;
        }

        Children.Add(new Border { BorderBrush = LimitRule, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 0), Margin = new Thickness(0, 6, 0, 0), Child = block });
    }

    private static readonly SolidColorBrush LimitTrack = Frozen(0x1E, 0x20, 0x26);
    private static readonly SolidColorBrush LimitRule = FrozenArgb(0x14, 0xFF, 0xFF, 0xFF);

    private static SolidColorBrush FrozenArgb(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private Border Row(AgentSession s, IslandPalette p)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Fill = StateBrush(s.State, p), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = s.Project, FontFamily = TextFont, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = p.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock
        {
            Text = s.State == AgentState.Error ? $"{s.Action} ({s.LastError})" : s.Action,
            FontFamily = TextFont,
            FontSize = 12,
            Foreground = p.TextSecondary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = s.Detail,
        });
        var elapsed = DateTimeOffset.UtcNow - s.StartedAt;
        var time = new TextBlock
        {
            Text = elapsed.TotalHours >= 1 ? elapsed.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : elapsed.ToString(@"m\:ss", CultureInfo.InvariantCulture),
            FontFamily = TextFont,
            FontSize = 12,
            Foreground = p.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(time, 2);
        grid.Children.Add(dot);
        grid.Children.Add(text);
        grid.Children.Add(time);

        var row = new Border { Child = grid, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 2) };
        row.MouseEnter += (_, _) => row.Background = p.Raised;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        var id = s.Id;
        row.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _hub.Focus(id);
        };
        System.Windows.Automation.AutomationProperties.SetName(row, $"{s.Project}: {s.Action}. Open its terminal");
        return row;
    }

    private static Brush StateBrush(AgentState state, IslandPalette p) => state switch
    {
        // The prototype's running blue (the monochrome accent would read as "idle").
        AgentState.Working => Frozen(0x7F, 0xA2, 0xFF),
        AgentState.NeedsInput => Frozen(0xFF, 0xB0, 0x20),
        AgentState.Done => Frozen(0x34, 0xC7, 0x7B),
        AgentState.Error => Frozen(0xFF, 0x4D, 0x4F),
        _ => p.TextSecondary,
    };

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
