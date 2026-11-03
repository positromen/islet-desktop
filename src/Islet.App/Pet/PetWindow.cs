using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.Platform.Windows;

namespace Islet.App.Pet;

/// <summary>
/// PET-01: Pip's window. Topmost, a tool window that never takes focus, per-pixel transparent:
/// only Pip's drawn shape catches the mouse. Sized for the current scale with room for squash
/// and tilt; positioned by its ground point.
/// </summary>
public sealed class PetWindow : Window
{
    // Room around the 64 DIP rig (at 100%) for squash, tilt and the sprout glow.
    private const double BoxWidth = 96;
    private const double BoxHeight = 84;
    private const double GroundInset = 2;

    public PetWindow()
    {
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

    public PipVisual Pip { get; } = new();

    public nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Applies the scale (0.5–2) and keeps the same ground point.</summary>
    public void SetScale(double scale)
    {
        var ground = GroundPoint;
        Width = BoxWidth * scale;
        Height = BoxHeight * scale;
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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(Handle, clickThrough: false);
    }
}
