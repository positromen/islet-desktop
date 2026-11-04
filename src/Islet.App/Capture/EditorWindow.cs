using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Themes;
using Islet.Core.Activities;
using Islet.Core.Capture;
using Islet.Core.Island;

namespace Islet.App.Capture;

public enum EditTool
{
    Crop,
    Arrow,
    Box,
    Highlight,
    Text,
    Pixelate,
}

/// <summary>
/// TLS-09: the screenshot editor. Crop, arrow, box, highlight, text and pixelate (redaction that
/// replaces the pixels), undo and redo (Ctrl+Z, Ctrl+Y), then Save (a new file in Pictures\Islet,
/// also copied), Copy, or Pin (a floating copy that stays on top). Esc closes.
/// </summary>
public sealed class EditorWindow : Window
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly string[] Colours = [ActivityBanner.Red, ActivityBanner.Amber, ActivityBanner.Green, "#7FA2FF", ActivityBanner.Ink];

    private readonly CaptureService _capture;
    private readonly IslandPalette _palette;
    private readonly CapturedImage _source;
    private readonly EditHistory _history = new();
    private readonly System.Windows.Controls.Image _view = new() { Stretch = Stretch.Fill };
    private readonly PreviewLayer _preview = new();
    private readonly Canvas _surface = new() { Background = Brushes.Transparent, Cursor = Cursors.Cross, ClipToBounds = true };
    private readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _swatches = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
    private EditTool _tool = EditTool.Arrow;
    private string _colour = ActivityBanner.Red;
    private Point? _start;
    private TextBox? _typing;
    private CapturedImage _rendered;

    private readonly Action<CapturedImage>? _lens;

    public EditorWindow(CaptureService capture, IslandPalette palette, CapturedImage image, Action<CapturedImage>? lens = null)
    {
        _capture = capture;
        _lens = lens;
        _palette = palette;
        _source = image;
        _rendered = image;
        Title = "Islet editor";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        ShowInTaskbar = true;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        RenderOptions.SetBitmapScalingMode(_view, BitmapScalingMode.HighQuality);

        // The image and the drawing surface share image-pixel coordinates; the Viewbox scales both.
        var stage = new Grid { Width = image.Width, Height = image.Height };
        stage.Children.Add(_view);
        stage.Children.Add(_preview);
        stage.Children.Add(_surface);
        var viewbox = new Viewbox { Child = stage, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 10, 0, 0) };

        BuildTools();
        var bar = new DockPanel { LastChildFill = false };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, act) in new (string, Action)[] { ("Undo", Undo), ("Redo", Redo), ("Copy", Copy), ("Lens", Lens), ("Pin", Pin), ("Save", Save), ("Close", Close) })
        {
            actions.Children.Add(Chip(label, label == "Save", () => act()));
        }

        DockPanel.SetDock(actions, Dock.Right);
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(_tools);
        left.Children.Add(_swatches);
        bar.Children.Add(left);
        bar.Children.Add(actions);

        var layout = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        layout.Children.Add(bar);
        layout.Children.Add(viewbox);
        Content = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(12),
            BorderBrush = palette.Stroke,
            BorderThickness = new Thickness(1),
            Child = layout,
        };
        bar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };

        _surface.MouseLeftButtonDown += OnDown;
        _surface.MouseMove += OnMove;
        _surface.MouseLeftButtonUp += OnUp;
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => FitToScreen();
        Refresh();
    }

    /// <summary>Applies edits without the mouse (the developer menu's check of the editor).</summary>
    public void Apply(IEnumerable<EditOp> ops)
    {
        ArgumentNullException.ThrowIfNull(ops);
        foreach (var op in ops)
        {
            _history.Do(op);
        }

        Refresh();
    }

    public CapturedImage Result => _rendered;

    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // Never narrower than the toolbar (tools, colours and actions on one row).
        var toolbar = ((FrameworkElement)((DockPanel)((Border)Content).Child).Children[0]);
        toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = Math.Clamp(Math.Max((_source.Width / scale) + 26, toolbar.DesiredSize.Width + 40), 480, area.Width * 0.95);
        var height = Math.Clamp((_source.Height / scale) + 80, 320, area.Height * 0.9);
        Width = width;
        Height = height;
        Left = area.Left + ((area.Width - width) / 2);
        Top = area.Top + ((area.Height - height) / 2);
    }

    private void BuildTools()
    {
        _tools.Children.Clear();
        foreach (var tool in Enum.GetValues<EditTool>())
        {
            var value = tool;
            _tools.Children.Add(Chip(tool.ToString(), tool == _tool, () =>
            {
                CommitText();
                _tool = value;
                BuildTools();
            }));
        }

        _swatches.Children.Clear();
        foreach (var colour in Colours)
        {
            var value = colour;
            var dot = new Border
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(3, 0, 3, 0),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(IslandPalette.ParseColor(colour, Colors.Red)),
                BorderBrush = colour == _colour ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(dot, $"Colour {colour}");
            dot.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _colour = value;
                BuildTools();
            };
            _swatches.Children.Add(dot);
        }
    }

    private Border Chip(string label, bool on, Action click)
    {
        var chip = new Border
        {
            Height = 28,
            Padding = new Thickness(11, 0, 11, 0),
            Margin = new Thickness(0, 0, 4, 0),
            CornerRadius = new CornerRadius(14),
            Background = on ? new SolidColorBrush(_palette.Accent) : _palette.Raised,
            Cursor = Cursors.Hand,
            Child = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = on ? _palette.OnAccent : _palette.TextPrimary, VerticalAlignment = VerticalAlignment.Center },
        };
        System.Windows.Automation.AutomationProperties.SetName(chip, label);
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return chip;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(_surface);
        if (_tool == EditTool.Text)
        {
            CommitText();
            StartText(at);
            e.Handled = true;
            return;
        }

        _start = at;
        _surface.CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_start is { } start)
        {
            _preview.Show(OpFor(start, e.GetPosition(_surface)));
        }
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_start is not { } start)
        {
            return;
        }

        _surface.ReleaseMouseCapture();
        _start = null;
        _preview.Show(null);
        if (OpFor(start, e.GetPosition(_surface)) is { } op)
        {
            _history.Do(op);
            Refresh();
        }
    }

    private EditOp? OpFor(Point a, Point b)
    {
        var area = new PixelRect((int)Math.Min(a.X, b.X), (int)Math.Min(a.Y, b.Y), (int)Math.Max(a.X, b.X), (int)Math.Max(a.Y, b.Y));
        var width = Math.Max(3, _source.Width / 400.0);
        if (_tool != EditTool.Arrow && (area.Width < 3 || area.Height < 3))
        {
            return null;
        }

        return _tool switch
        {
            EditTool.Arrow when (b - a).Length >= 4 => new ArrowOp(new(a.X, a.Y), new(b.X, b.Y), _colour, width),
            EditTool.Box => new BoxOp(area, _colour, width),
            EditTool.Highlight => new HighlightOp(area, _colour == ActivityBanner.Ink ? ActivityBanner.Amber : _colour),
            EditTool.Pixelate => new PixelateOp(area, Math.Max(8, _source.Width / 160)),
            EditTool.Crop => new CropOp(area),
            _ => null,
        };
    }

    private void StartText(Point at)
    {
        _typing = new TextBox
        {
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            FontSize = Math.Max(18, _source.Height / 40.0),
            Foreground = new SolidColorBrush(IslandPalette.ParseColor(_colour, Colors.Red)),
            Background = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)),
            BorderThickness = new Thickness(0),
            MinWidth = 60,
        };
        Canvas.SetLeft(_typing, at.X);
        Canvas.SetTop(_typing, at.Y);
        _surface.Children.Add(_typing);
        _typing.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitText();
                e.Handled = true;
            }
        };
        _typing.Focus();
    }

    private void CommitText()
    {
        if (_typing is not { } box)
        {
            return;
        }

        _typing = null;
        _surface.Children.Remove(box);
        if (box.Text.Trim().Length > 0)
        {
            _history.Do(new TextOp(new(Canvas.GetLeft(box), Canvas.GetTop(box)), box.Text.Trim(), _colour, box.FontSize));
            Refresh();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_typing is not null)
        {
            if (e.Key == Key.Escape)
            {
                _surface.Children.Remove(_typing);
                _typing = null;
                e.Handled = true;
            }

            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Z when Keyboard.Modifiers == ModifierKeys.Control:
                Undo();
                break;
            case Key.Y when Keyboard.Modifiers == ModifierKeys.Control:
                Redo();
                break;
            case Key.C when Keyboard.Modifiers == ModifierKeys.Control:
                Copy();
                break;
            case Key.S when Keyboard.Modifiers == ModifierKeys.Control:
                Save();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Undo()
    {
        _history.Undo();
        Refresh();
    }

    private void Redo()
    {
        _history.Redo();
        Refresh();
    }

    // The crop shows only once saved or copied, so it can still be moved; the rest draws live.
    private void Refresh()
    {
        _rendered = EditRenderer.Render(_source, _history.Ops);
        var preview = EditRenderer.Render(_source, [.. _history.Ops.Where(o => o is not CropOp)]);
        _view.Source = CaptureService.ToBitmap(preview);
        _preview.Crop = _history.Crop;
    }

    private void Copy()
    {
        CommitText();
        _capture.Copy(_rendered);
    }

    private void Save()
    {
        CommitText();
        if (_capture.Save(_rendered, CaptureKind.Region) is not null)
        {
            Close();
        }
    }

    // TLS-06: the edited image goes to the clipboard and Google Lens opens to paste it into.
    private void Lens()
    {
        CommitText();
        _lens?.Invoke(_rendered);
    }

    private void Pin()
    {
        CommitText();
        new PinWindow(_rendered).Show();
    }

    /// <summary>The shape being dragged, and the crop frame.</summary>
    private sealed class PreviewLayer : FrameworkElement
    {
        private static readonly SolidColorBrush Shade = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)));
        private static readonly Pen Frame = Freeze(new Pen(Brushes.White, 2) { DashStyle = DashStyles.Dash });
        private EditOp? _op;
        private PixelRect? _crop;

        public PreviewLayer() => IsHitTestVisible = false;

        public PixelRect? Crop
        {
            get => _crop;
            set
            {
                _crop = value;
                InvalidateVisual();
            }
        }

        public void Show(EditOp? op)
        {
            _op = op;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (((_op as CropOp)?.Area ?? _crop) is { } crop)
            {
                var keep = new Rect(crop.Left, crop.Top, crop.Width, crop.Height);
                var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
                drawingContext.DrawGeometry(Shade, null, new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(keep)));
                drawingContext.DrawRectangle(null, Frame, keep);
            }

            if (_op is { } op and not CropOp)
            {
                if (op is PixelateOp p)
                {
                    drawingContext.DrawRectangle(null, Frame, new Rect(p.Area.Left, p.Area.Top, p.Area.Width, p.Area.Height));
                }
                else
                {
                    EditRenderer.Draw(drawingContext, op);
                }
            }
        }

        private static T Freeze<T>(T freezable)
            where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }
}

/// <summary>A screenshot pinned on top of everything: drag to move, double-click or Esc to close.</summary>
public sealed class PinWindow : Window
{
    public PinWindow(CapturedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Title = "Islet pin";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        BorderThickness = new Thickness(1);
        var view = new System.Windows.Controls.Image { Source = CaptureService.ToBitmap(image), Stretch = Stretch.None, Cursor = Cursors.SizeAll };
        Content = view;
        Loaded += (_, _) =>
        {
            // Physical pixels at 1:1 on this display.
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            view.Width = image.Width / scale;
            view.Height = image.Height / scale;
            view.Stretch = Stretch.Fill;
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                Close();
            }
            else
            {
                DragMove();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }
}
