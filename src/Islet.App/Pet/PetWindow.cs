using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.Platform.Windows;

namespace Islet.App.Pet;

/// <summary>
/// PET-01: the pet's window (Pip or a sprite character). Topmost, a tool window that never takes focus, per-pixel transparent:
/// only Pip's drawn shape catches the mouse. Sized for the current scale with room for squash
/// and tilt; positioned by its ground point.
/// </summary>
public sealed class PetWindow : Window
{
    private const double GroundInset = 2;

    private readonly System.Windows.Shapes.Ellipse _ring;

    public PetWindow(PetVisual pip)
    {
        Pip = pip;
        Title = Islet.Core.Branding.PetName;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = false;
        _ring = new System.Windows.Shapes.Ellipse { StrokeThickness = 3, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        var root = new System.Windows.Controls.Canvas();
        root.Children.Add(_ring);
        root.Children.Add(Pip);
        Content = root;
        SizeChanged += (_, _) =>
        {
            Pip.Width = ActualWidth;
            Pip.Height = ActualHeight;
        };
        System.Windows.Automation.AutomationProperties.SetName(this, Islet.Core.Branding.PetName);
    }

    public PetVisual Pip { get; }

    /// <summary>PET-07: the pointer pressed on the character, moved while held, released. Screen DIPs.</summary>
    public event EventHandler<Point>? PointerPressed;

    public event EventHandler<Point>? PointerDragged;

    public event EventHandler<Point>? PointerReleased;

    /// <summary>The pointer moved over the character without a button down (petting).</summary>
    public event EventHandler<Point>? Hovered;

    public event EventHandler? HoverEnded;

    /// <summary>PET-09: the Find My Pet ring, t from 0 to 1 (null hides it).</summary>
    public void SetRing(double? t, Color color)
    {
        if (t is not { } progress)
        {
            _ring.Visibility = Visibility.Collapsed;
            return;
        }

        var size = (0.35 + (0.65 * progress)) * Math.Min(Width, Height);
        _ring.Width = _ring.Height = size;
        System.Windows.Controls.Canvas.SetLeft(_ring, (Width - size) / 2);
        System.Windows.Controls.Canvas.SetTop(_ring, (Height - size) / 2);
        _ring.Stroke = new SolidColorBrush(color);
        _ring.Opacity = 1 - progress;
        _ring.Visibility = Visibility.Visible;
    }

    public nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Applies the scale (0.5–2) and keeps the same ground point.</summary>
    public void SetScale(double scale)
    {
        var ground = GroundPoint;
        Width = Pip.Box.Width * scale;
        Height = Pip.Box.Height * scale;
        Pip.Scale = scale;
        Pip.Ground = new Point(Width / 2, Height - (GroundInset * scale));
        PlaceGround(ground);
    }

    /// <summary>The screen point (DIPs) between Pip's feet.</summary>
    public Point GroundPoint => new(Left + (Width / 2), Top + Height - (GroundInset * Pip.Scale));

    public void PlaceGround(Point ground)
    {
        if (double.IsNaN(ground.X) || double.IsNaN(ground.Y))
        {
            return;
        }

        Left = ground.X - (Width / 2);
        Top = ground.Y - Height + (GroundInset * Pip.Scale);
    }

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        PointerPressed?.Invoke(this, OnScreen(e.GetPosition(this)));
        e.Handled = true;
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            PointerDragged?.Invoke(this, OnScreen(e.GetPosition(this)));
        }
        else
        {
            Hovered?.Invoke(this, OnScreen(e.GetPosition(this)));
        }
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            PointerReleased?.Invoke(this, OnScreen(e.GetPosition(this)));
        }
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        HoverEnded?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(Handle, clickThrough: false);
    }

    private Point OnScreen(Point inWindow) => new(Left + inWindow.X, Top + inWindow.Y);
}
