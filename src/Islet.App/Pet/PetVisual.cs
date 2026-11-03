using System.Windows;
using System.Windows.Media;
using Islet.Core.Pet;

namespace Islet.App.Pet;

/// <summary>A character the pet window can show: the vector rig (Pip) or a sprite character.</summary>
public abstract class PetVisual : FrameworkElement
{
    private double _scale = 1;

    /// <summary>Where the ground point between the feet sits in this element, in DIPs.</summary>
    public Point Ground { get; set; }

    public double Scale
    {
        get => _scale;
        set
        {
            _scale = value;
            InvalidateVisual();
        }
    }

    /// <summary>Window size at 100%, with room for the widest pose, squash and tilt.</summary>
    public abstract Size Box { get; }

    /// <summary>How tall the character stands at 100% (the bubble sits just above it).</summary>
    public abstract double StandingHeight { get; }

    /// <summary>Half the footprint at 100%, so the body never hangs past a screen edge.</summary>
    public abstract double HalfWidth { get; }

    public virtual void SetAccent(Color accent)
    {
    }

    /// <summary>Draws a pose; <paramref name="reaction"/> names a one-shot sprite clip (the rig ignores it).</summary>
    public abstract void Show(PipPose pose, PipExpression expression, PetActivity activity, string? reaction);
}
