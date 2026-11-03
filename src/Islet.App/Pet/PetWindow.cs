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
        Content = Pip;
        System.Windows.Automation.AutomationProperties.SetName(this, Islet.Core.Branding.PetName);
    }

    public PetVisual Pip { get; }

    /// <summary>PET-07: the pointer pressed on the character, moved while held, released. Screen DIPs.</summary>
    public event EventHandler<Point>? PointerPressed;

    public event EventHandler<Point>? PointerDragged;

    public event EventHandler<Point>? PointerReleased;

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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(Handle, clickThrough: false);
    }

    private Point OnScreen(Point inWindow) => new(Left + inWindow.X, Top + inWindow.Y);
}
