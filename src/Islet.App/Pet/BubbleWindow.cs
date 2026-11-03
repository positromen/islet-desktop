using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Islet.Core.Pet;
using Islet.Platform.Windows;

namespace Islet.App.Pet;

/// <summary>
/// PET-10: the speech bubble above the pet. Click-through, never takes focus. A hidden copy of
/// the whole line sizes the bubble up front, so it doesn't grow while the text types out.
/// </summary>
public sealed class BubbleWindow : Window
{
    public const double MaxTextWidth = 210;

    private static readonly FontFamily Baloo = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Baloo 2");
    private static readonly Brush Ink = Frozen(Color.FromRgb(0x2A, 0x25, 0x21));
    private static readonly Brush Paper = Frozen(Color.FromRgb(0xFF, 0xFD, 0xF8));
    private static readonly Brush Edge = Frozen(Color.FromArgb(0xB3, 0x3B, 0x35, 0x2F));

    private readonly TextBlock _shown;
    private readonly TextBlock _sizer;
    private readonly Path _tail;
    private readonly Border _box;
    private string? _text;

    public BubbleWindow()
    {
        Title = "Pet speech bubble";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        IsHitTestVisible = false;

        _sizer = Text();
        _sizer.Visibility = Visibility.Hidden;
        _shown = Text();
        var text = new Grid();
        text.Children.Add(_sizer);
        text.Children.Add(_shown);
        _box = new Border
        {
            Background = Paper,
            BorderBrush = Edge,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 6, 12, 7),
            Child = text,
        };
        _tail = new Path
        {
            Data = Geometry.Parse("M 0,0 L 7,9 L 14,0"),
            Fill = Paper,
            Stroke = Edge,
            StrokeThickness = 1.5,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var root = new Grid { Margin = new Thickness(2) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_box, 1);
        root.Children.Add(_box);
        root.Children.Add(_tail);
        Content = root;
        System.Windows.Automation.AutomationProperties.SetName(this, "Pet speech bubble");
    }

    /// <summary>Shows a frame; returns the bubble's size so the caller can place it.</summary>
    public Size Show(BubbleFrame frame, bool below)
    {
        if (frame.Text != _text)
        {
            _text = frame.Text;
            _sizer.Text = frame.Text;
            System.Windows.Automation.AutomationProperties.SetName(this, frame.Text);
        }

        _shown.Text = frame.Visible;
        Opacity = frame.Opacity;

        // The tail points down at the pet, or up when the bubble sits below it.
        Grid.SetRow(_tail, below ? 0 : 2);
        _tail.RenderTransform = below ? new ScaleTransform(1, -1, 0, 4.5) : Transform.Identity;
        _tail.Margin = below ? new Thickness(0, 0, 0, -1.5) : new Thickness(0, -1.5, 0, 0);
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        return new Size(ActualWidth, ActualHeight);
    }

    public void PlaceAt(double left, double top, double tailX)
    {
        Left = left;
        Top = top;
        _tail.Margin = new Thickness(Math.Max(8, tailX - 7 - 2), _tail.Margin.Top, 0, _tail.Margin.Bottom);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(new WindowInteropHelper(this).Handle, clickThrough: true);
    }

    private static TextBlock Text() => new()
    {
        FontFamily = Baloo,
        FontSize = 15,
        FontWeight = FontWeights.Medium,
        Foreground = Ink,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = MaxTextWidth,
        MaxHeight = 2 * 22,
        TextTrimming = TextTrimming.CharacterEllipsis,
        LineHeight = 20,
    };

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
