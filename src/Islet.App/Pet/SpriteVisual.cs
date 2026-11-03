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
        Box = new Size(Math.Ceiling(widest + 12), Math.Ceiling(tallest + 10));
    }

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

        // Feet stay planted: breathing scales from the ground point; facing mirrors around it.
        var m = new Matrix();
        m.Scale(_pose.Facing * _pose.BreathX, _pose.BreathY);
        m.Translate(Ground.X, Ground.Y + (_pose.Bob * Scale * 0.6));
        drawingContext.PushTransform(new MatrixTransform(m));
        drawingContext.DrawImage(frame, new Rect(-width / 2, -height + pad, width, height));
        drawingContext.Pop();
    }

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
