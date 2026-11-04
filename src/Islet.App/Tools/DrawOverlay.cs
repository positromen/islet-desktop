using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Themes;
using Islet.Core.Activities;
using Islet.Core.Island;
using Islet.Platform.Displays;

namespace Islet.App.Tools;

/// <summary>
/// TLS-12: Ctrl+Alt+D. A transparent ink layer over every monitor (pen, highlighter, eraser, five
/// colours, Clear); Esc, Done or Ctrl+Alt+D again closes it and the drawing goes with it.
/// </summary>
public sealed class DrawSession
{
    private readonly List<DrawOverlay> _overlays = [];

    public bool Open => _overlays.Count > 0;

    public void Toggle()
    {
        if (Open)
        {
            Close();
            return;
        }

        foreach (var display in Displays.All())
        {
            var overlay = new DrawOverlay(this, display);
            _overlays.Add(overlay);
            overlay.Show();
        }

        _overlays.FirstOrDefault(o => o.Display.IsPrimary)?.Activate();
    }

    public void Close()
    {
        foreach (var overlay in _overlays.ToList())
        {
            overlay.CloseOverlay();
        }

        _overlays.Clear();
    }

    public void Clear()
    {
        foreach (var overlay in _overlays)
        {
            overlay.ClearInk();
        }
    }

    /// <summary>Strokes on every monitor (the developer menu's check).</summary>
    public int StrokeCount => _overlays.Sum(o => o.Strokes);

    /// <summary>Draws a stroke without the pen (the developer menu's check).</summary>
    public void DrawTestStroke() => _overlays.FirstOrDefault()?.TestStroke();
}

public sealed class DrawOverlay : Window
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly string[] Colours = [ActivityBanner.Red, ActivityBanner.Amber, ActivityBanner.Green, "#7FA2FF", ActivityBanner.Ink];

    private readonly DrawSession _session;
    private readonly InkCanvas _ink = new() { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.Pen };
    private readonly StackPanel _bar = new() { Orientation = Orientation.Horizontal };
    private string _tool = "Pen";
    private string _colour = ActivityBanner.Red;
    private bool _closing;

    public DrawOverlay(DrawSession session, DisplayInfo display)
    {
        _session = session;
        Display = display;
        Title = "Islet draw";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;

        var root = new Grid();
        root.Children.Add(_ink);
        root.Children.Add(new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 18, 0, 0),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = _bar,
            Visibility = display.IsPrimary ? Visibility.Visible : Visibility.Collapsed,
        });
        Content = root;
        Apply();

        SourceInitialized += (_, _) => Islet.Platform.Windows.WindowStyles.Place(new WindowInteropHelper(this).Handle, display.Bounds.Left, display.Bounds.Top, display.Bounds.Width, display.Bounds.Height);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _session.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && _ink.Strokes.Count > 0)
            {
                _ink.Strokes.RemoveAt(_ink.Strokes.Count - 1);
                e.Handled = true;
            }
        };
        Closing += (_, e) =>
        {
            if (!_closing)
            {
                e.Cancel = true;
                _session.Close();
            }
        };
    }

    public DisplayInfo Display { get; }

    public int Strokes => _ink.Strokes.Count;

    public void ClearInk() => _ink.Strokes.Clear();

    public void CloseOverlay()
    {
        _closing = true;
        _ink.Strokes.Clear();
        Close();
    }

    public void TestStroke()
    {
        var points = new StylusPointCollection(Enumerable.Range(0, 20).Select(i => new StylusPoint(100 + (i * 10), 300 + (Math.Sin(i / 3.0) * 30))));
        _ink.Strokes.Add(new Stroke(points, _ink.DefaultDrawingAttributes.Clone()));
    }

    // Tool and colour → the ink's drawing attributes, and the toolbar redrawn.
    private void Apply()
    {
        var colour = IslandPalette.ParseColor(_colour, Colors.Red);
        _ink.EditingMode = _tool == "Eraser" ? InkCanvasEditingMode.EraseByStroke : InkCanvasEditingMode.Ink;
        _ink.DefaultDrawingAttributes = _tool == "Highlighter"
            ? new DrawingAttributes { Color = colour, Width = 18, Height = 18, IsHighlighter = true, StylusTip = StylusTip.Rectangle, FitToCurve = true }
            : new DrawingAttributes { Color = colour, Width = 4, Height = 4, FitToCurve = true };

        _bar.Children.Clear();
        foreach (var tool in new[] { "Pen", "Highlighter", "Eraser" })
        {
            var value = tool;
            _bar.Children.Add(Chip(tool, tool == _tool, () =>
            {
                _tool = value;
                Apply();
            }));
        }

        foreach (var hex in Colours)
        {
            var value = hex;
            var dot = new Border
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(3, 0, 3, 0),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(IslandPalette.ParseColor(hex, Colors.Red)),
                BorderBrush = hex == _colour ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(dot, $"Ink colour {hex}");
            dot.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _colour = value;
                if (_tool == "Eraser")
                {
                    _tool = "Pen";
                }

                Apply();
            };
            _bar.Children.Add(dot);
        }

        _bar.Children.Add(Chip("Clear", false, _session.Clear));
        _bar.Children.Add(Chip("Done", true, _session.Close));
    }

    private static Border Chip(string label, bool on, Action click)
    {
        var chip = new Border
        {
            Height = 28,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(2, 0, 2, 0),
            CornerRadius = new CornerRadius(14),
            Background = on ? new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xF7)) : Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = on ? Brushes.Black : new SolidColorBrush(Color.FromRgb(0x8D, 0x95, 0xA3)), VerticalAlignment = VerticalAlignment.Center },
        };
        System.Windows.Automation.AutomationProperties.SetName(chip, label);
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return chip;
    }
}
