using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Pet;

namespace Islet.App.Pet;

/// <summary>
/// A sprite character (Assets/Pets/&lt;id&gt;: frames plus pet.json from scripts/make-pet-sprites.py).
/// Frames are decoded once and frozen. Breathing, bob and facing come from the same
/// <see cref="PipPose"/> as the vector rig, so behaviour code doesn't care which character it drives.
/// </summary>
public sealed class SpriteVisual : PetVisual
{
    /// <summary>Character height at 100%, in DIPs.</summary>
    public const double CharacterHeight = 76;

    private readonly SpriteCharacter _character;
    private readonly Dictionary<string, BitmapSource[]> _frames;
    private PipPose _pose;
    private PipExpression _expression;
    private PetActivity _activity;
    private string? _reaction;

    public SpriteVisual(string id)
    {
        (_character, _frames) = Load(id);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        var factor = CharacterHeight / _character.CharacterHeight;
        var widest = _character.Clips.Values.Max(c => c.Width) * factor;
        var tallest = _character.Clips.Values.Max(c => c.Height) * factor;

        // Room above the tallest pose for a jump (35% of his height) and the hearts or Z's.
        Box = new Size(Math.Ceiling(widest + 12), Math.Ceiling(tallest + 10 + (CharacterHeight * 0.36) + EffectRoom));
    }

    private const double EffectRoom = 14;

    public override Size Box { get; }

    public override double HalfWidth => 28;

    public override double StandingHeight => CharacterHeight;

    public override void Show(PipPose pose, PipExpression expression, PetActivity activity, string? reaction)
    {
        _reaction = reaction;
        _pose = pose;
        _expression = expression;
        _activity = activity;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var (clip, index) = SpriteClips.FrameFor(_character, _pose, _expression, _activity, _reaction);
        var frame = _frames[clip][index];
        var info = _character.Clips[clip];
        var factor = CharacterHeight / _character.CharacterHeight * Scale;
        var width = info.Width * factor;
        var height = info.Height * factor;
        var pad = _character.Pad * factor;

        // The pose's own motion (the prototype's bob, shake, sway…) only on the ground: lifted,
        // thrown or landing, his physics is the motion.
        var onGround = _activity is PetActivity.Standing or PetActivity.Talking or PetActivity.Sitting or PetActivity.Napping or PetActivity.Dancing or PetActivity.Walking;
        var motion = onGround ? PoseMotions.At(PoseMotions.For(clip), _pose.Time) : MotionFrame.Rest;
        var tall = CharacterHeight * Scale;

        // Feet stay planted: breathing and stretching scale from the ground point, tilts turn
        // around it, facing mirrors around it.
        var m = new Matrix();
        m.Scale(_pose.Facing * _pose.BreathX, _pose.BreathY * motion.StretchY);
        m.Rotate(motion.TiltDegrees);
        m.Translate(Ground.X + (motion.Shift * tall), Ground.Y + (_pose.Bob * Scale * 0.6) - (motion.Lift * tall));
        drawingContext.PushTransform(new MatrixTransform(m));
        drawingContext.DrawImage(frame, new Rect(-width / 2, -height + pad, width, height));
        drawingContext.Pop();

        if (clip is "sleep" or "asleep")
        {
            DrawFloaters(drawingContext, "Z", Brushes.White, height, Sleep);
        }
        else if (clip == "love")
        {
            DrawFloaters(drawingContext, "♥", LoveBrush, height, Love);
        }
    }

    // zFloat: three Z's rising up and to the right over 2.4 s, 0.8 s apart; heartUp: three hearts
    // rising 34 px over 1.6 s, 0.5 s apart (prototype sizes, of its 68 px pet).
    private static readonly FloaterStyle Sleep = new(2.4, 0.8, 0.62, 0.62, 16.0 / 68, -30.0 / 68, 11, 3);
    private static readonly FloaterStyle Love = new(1.6, 0.5, 0.25, -0.22, 0, -34.0 / 68, 14, 4);
    private static readonly SolidColorBrush LoveBrush = Frozen(Color.FromRgb(0xFF, 0x5F, 0xA2));

    private void DrawFloaters(DrawingContext drawingContext, string glyph, Brush brush, double poseHeight, FloaterStyle style)
    {
        var tall = CharacterHeight * Scale;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (var i = 0; i < 3; i++)
        {
            var t = ((_pose.Time - (i * style.Stagger)) / style.Period % 1 + 1) % 1;
            var opacity = t < 0.25 ? t / 0.25 : 1 - ((t - 0.25) / 0.75);
            var size = (style.Size + (style.SizeStep * (i % 3))) * Scale * (1 + (0.5 * t));
            var text = new FormattedText(glyph, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, FloaterFont, size, brush, dpi);
            var x = Ground.X + ((style.X + (i * style.XStep)) * tall * 0.5 * _pose.Facing) + (style.DriftX * tall * t);
            var y = Ground.Y - poseHeight + (style.DriftY * tall * t) - text.Height;
            drawingContext.PushOpacity(Math.Clamp(opacity, 0, 1));
            drawingContext.DrawText(text, new Point(x - (text.Width / 2), y));
            drawingContext.Pop();
        }
    }

    private static readonly Typeface FloaterFont = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.ExtraBold, FontStretches.Normal);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>A floater's cycle, stagger, start (fractions of half his height from centre), per-floater step, drift and size.</summary>
    private sealed record FloaterStyle(double Period, double Stagger, double X, double XStep, double DriftX, double DriftY, double Size, double SizeStep);

    private static (SpriteCharacter, Dictionary<string, BitmapSource[]>) Load(string id)
    {
        var root = $"pack://application:,,,/Assets/Pets/{id}/";
        using var json = Application.GetResourceStream(new Uri(root + "pet.json")).Stream;
        using var doc = JsonDocument.Parse(json);
        var clips = new Dictionary<string, SpriteClip>();
        var frames = new Dictionary<string, BitmapSource[]>();
        foreach (var clip in doc.RootElement.GetProperty("clips").EnumerateObject())
        {
            var c = clip.Value;
            var info = new SpriteClip(clip.Name, c.GetProperty("frames").GetInt32(), c.GetProperty("fps").GetDouble(), c.GetProperty("loop").GetBoolean(), c.GetProperty("width").GetInt32(), c.GetProperty("height").GetInt32());
            clips[clip.Name] = info;
            frames[clip.Name] = [.. Enumerable.Range(0, info.Frames).Select(i => Decode(new Uri($"{root}{clip.Name}_{i}.png")))];
        }

        var character = new SpriteCharacter(id, doc.RootElement.GetProperty("height").GetInt32(), doc.RootElement.GetProperty("pad").GetInt32(), clips);
        return (character, frames);
    }

    private static BitmapImage Decode(Uri uri)
    {
        using var stream = Application.GetResourceStream(uri).Stream;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
